using System.Diagnostics;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;
using ThemeMode = GimboCovery.Core.Settings.ThemeMode;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

public sealed record Choice(string Label, int Value)
{
    public override string ToString() => Label;
}

public sealed partial class MainViewModel
{
    public static List<Choice> LanguageChoices { get; } =
        [new(L.T("Wie Windows", "Like Windows"), (int)UiLanguage.Auto), new("Deutsch", (int)UiLanguage.German), new("English", (int)UiLanguage.English)];

    public static List<Choice> ThemeChoices { get; } =
        [new(L.T("Wie Windows", "Like Windows"), (int)ThemeMode.System), new(L.T("Hell", "Light"), (int)ThemeMode.Light), new(L.T("Dunkel", "Dark"), (int)ThemeMode.Dark)];

    public int LanguageValue
    {
        get => (int)Settings.Language;
        set
        {
            if (value == (int)Settings.Language) return;
            Settings.Language = (UiLanguage)value;
            SaveSettings();
            Show(L.T("Die Sprache wechselt beim nächsten Start.", "The language changes on the next start."));
        }
    }

    public int ThemeValue
    {
        get => (int)Settings.Theme;
        set
        {
            Settings.Theme = (ThemeMode)value;
            SaveSettings();
            ThemeHelper.Apply(Settings.Theme);
        }
    }

    public static List<Choice> UpdateChoices { get; } =
        [new(L.T("Nur per Knopf", "Only on request"), (int)UpdateMode.Manual),
         new(L.T("Suchen und Bescheid geben", "Check and notify"), (int)UpdateMode.Notify),
         new(L.T("Automatisch installieren", "Install automatically"), (int)UpdateMode.Automatic)];

    public int UpdateValue { get => (int)Settings.Updates; set => Set(() => Settings.Updates = (UpdateMode)value); }

    public bool HideEmpty { get => Settings.HideEmpty; set { Set(() => Settings.HideEmpty = value); RefreshView(); } }

    private void Set(Action change, params string[] also)
    {
        change();
        SaveSettings();
        foreach (var p in also) OnPropertyChanged(p);
    }

    // ---------- Daten und Info ----------

    public string VersionText => "Gimbo Covery " + App.VersionText;

    [RelayCommand]
    private void BackupSettings()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = L.T("Einstellungen sichern", "Back up settings"),
            FileName = $"Gimbo-Covery-{L.T("Einstellungen", "Settings")}-{DateTime.Now:yyyy-MM-dd}.json",
            Filter = "JSON|*.json",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            SettingsStore.Export(dlg.FileName, Settings);
            Show(L.T("Einstellungen gesichert.", "Settings backed up."), InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, InfoBarSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task RestoreSettings()
    {
        // der Neustart danach bräche laufendes Speichern oder Umbenennen mittendrin ab
        if (Waiting()) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = L.T("Einstellungen wiederherstellen", "Restore settings"), Filter = "JSON|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            Store.PrepareRestore(dlg.FileName);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, InfoBarSeverity.Error);
            return;
        }
        var answer = await new Wpf.Ui.Controls.MessageBox
        {
            Title = L.T("Einstellungen wiederherstellen", "Restore settings"),
            Content = L.T("Gimbo Covery startet dafür neu. Der bisherige Stand bleibt als settings.vor-wiederherstellung.json erhalten.",
                          "Gimbo Covery restarts for this. The current state is kept as settings.vor-wiederherstellung.json."),
            PrimaryButtonText = L.T("Neu starten", "Restart"),
            CloseButtonText = L.T("Abbrechen", "Cancel"),
        }.ShowDialogAsync();
        if (answer != Wpf.Ui.Controls.MessageBoxResult.Primary)
        {
            Store.CancelRestore();
            return;
        }
        App.Restart(saveSettings: false);
    }

    [RelayCommand]
    private void ResetWindow() => (System.Windows.Application.Current.MainWindow as MainWindow)?.ResetPlace();

    [RelayCommand]
    private static void OpenProject() => Process.Start(new ProcessStartInfo("https://github.com/Hiarni/Gimbo-Covery") { UseShellExecute = true });

    // ---------- Update ----------

    [ObservableProperty]
    private string _updateText = "";

    private AppRelease? _release;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateNewsTitle), nameof(UpdateNews), nameof(HasUpdateNews))]
    private bool _updateReady;

    /// <summary>Neuerungen des gefundenen Updates (aus seinen Release-Notizen), wie in Gimbo Wall.</summary>
    public string UpdateNewsTitle => L.T("Das ist neu", "Release highlights") + " · v" + _release?.VersionText;
    public string UpdateNews => string.Join("\n", (_release?.News ?? []).Select(n => "✓  " + n));
    public bool HasUpdateNews => UpdateReady && _release?.News is { Length: > 0 };

    /// <summary>Im Hintergrund, beim Start und stündlich: alle 6 Stunden suchen, je nach Einstellung.</summary>
    public async Task CheckUpdateAutoAsync()
    {
        if (App.Demo is not null || Settings.Updates == UpdateMode.Manual) return;
        if (DateTime.Now - Settings.LastUpdateCheck >= TimeSpan.FromHours(6)) await CheckUpdate();
        // stündlich: ein gefundenes Update, das wegen eines Vorgangs oder Dialogs warten musste, jetzt einspielen
        InstallIfAutomatic();
    }

    /// <summary>Automatisch: einspielen, sobald nichts umgewandelt wird (sonst nach dem Umwandeln).</summary>
    public void InstallIfAutomatic()
    {
        // nicht, solange ein Dialog offen ist oder Funde da sind: der Neustart verwürfe, was dort wartet
        if (Settings.Updates == UpdateMode.Automatic && UpdateReady && _release?.Signed == true && Jobs.Count == 0 && Found.Count == 0 && !_installing
            && System.Windows.Application.Current.Windows.OfType<System.Windows.Window>().All(w => w == System.Windows.Application.Current.MainWindow || !w.IsVisible))
            _ = InstallUpdate();
    }

    private bool _installing;

    [RelayCommand]
    public async Task CheckUpdate()
    {
        Settings.LastUpdateCheck = DateTime.Now;
        SaveSettings();
        UpdateText = L.T("Suche nach Updates …", "Checking for updates …");
        try
        {
            using var http = AppUpdate.CreateClient();
            var r = await AppUpdate.CheckAsync(http);
            _release = r is not null && r.Version > AppUpdate.Norm(App.Version) ? r : null;
            UpdateReady = _release is not null;
            UpdateText = _release is null ? L.T("Aktuell.", "Up to date.") : L.T($"Version {_release.VersionText} ist da.", $"Version {_release.VersionText} is available.");
            if (_release is not null && Settings.Updates != UpdateMode.Automatic) Show(UpdateText + L.T(" Einstellungen → Allgemein → Aktualisieren.", " Settings → General → Update."));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            UpdateText = ex.Message;
        }
    }

    [RelayCommand]
    private async Task InstallUpdate()
    {
        if (_release is null || Environment.ProcessPath is not { } exe || _installing || Waiting()) return;
        _installing = true;
        Job? job = null;
        try
        {
            UpdateText = L.T("Lädt …", "Downloading …");
            job = StartJob(L.T($"Lädt das Update {_release.Version}", $"Downloading update {_release.Version}"), Wpf.Ui.Controls.SymbolRegular.ArrowDownload24);
            using var http = AppUpdate.CreateClient();
            var fresh = await AppUpdate.PrepareAsync(http, _release, exe, new Progress<double>(p =>
            {
                UpdateText = L.T($"Lädt … {p:P0}", $"Downloading … {p:P0}");
                job.Update(p, $"{p * 100:0} %", "GitHub");
            }));
            AppUpdate.Swap(exe, fresh);
            App.Restart(saveSettings: true, afterUpdate: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            UpdateText = ex.Message;
            Show(L.T("Update gescheitert: ", "Update failed: ") + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            _installing = false;
            job?.End();
        }
    }
}
