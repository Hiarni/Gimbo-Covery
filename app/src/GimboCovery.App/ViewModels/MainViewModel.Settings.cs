using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;
using GimboCovery.App.Services;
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

    public ThemeMode Design
    {
        get => Settings.Theme;
        set
        {
            Set(() => Settings.Theme = value);
            Theme.Apply(value);
        }
    }

    public bool SidebarLabels { get => Settings.SidebarLabels; set => Set(() => Settings.SidebarLabels = value, nameof(SidebarLabels), nameof(SidebarTip)); }
    public string SidebarTip => SidebarLabels ? L.T("Seitenleiste schmal, nur Symbole", "Narrow sidebar, icons only") : L.T("Seitenleiste mit Beschriftung", "Sidebar with labels");

    [RelayCommand]
    private void ToggleSidebar() => SidebarLabels = !SidebarLabels;

    /// <summary>App richtet Symbol und Fenster danach.</summary>
    public event Action? TrayChanged;

    public bool ShowTrayIcon
    {
        get => Settings.ShowTrayIcon;
        set
        {
            Set(() => Settings.ShowTrayIcon = value, nameof(ShowTrayIcon));
            TrayChanged?.Invoke();
        }
    }

    public bool CloseToTray { get => Settings.CloseToTray; set => Set(() => Settings.CloseToTray = value); }
    public bool NotifyDone { get => Settings.NotifyDone; set => Set(() => Settings.NotifyDone = value); }
    public bool NotifyUpdate { get => Settings.NotifyUpdate; set => Set(() => Settings.NotifyUpdate = value); }
    public bool PlaySound { get => Settings.PlaySound; set => Set(() => Settings.PlaySound = value); }

    public UpdateMode Updates { get => Settings.Updates; set => Set(() => Settings.Updates = value); }

    public bool HideEmpty { get => Settings.HideEmpty; set { Set(() => Settings.HideEmpty = value); Counts(); RefreshView(); } }

    private void Set(Action change, params string[] also)
    {
        change();
        SaveSettings();
        foreach (var p in also) OnPropertyChanged(p);
    }

    public string VersionText => App.VersionText;
    public string InstalledText => L.T("Installiert: Version ", "Installed: version ") + App.VersionText;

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
            Show(L.T("Einstellungen gesichert.", "Settings backed up."), Tone.Ok);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, Tone.Error);
        }
    }

    [RelayCommand]
    private void RestoreSettings()
    {
        // der Neustart danach bräche laufende Vorgänge ab
        if (Waiting()) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = L.T("Einstellungen wiederherstellen", "Restore settings"), Filter = "JSON|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            Store.PrepareRestore(dlg.FileName);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, Tone.Error);
            return;
        }
        if (!MayDrop(L.T("Neu starten", "Restart")) || !Dialog.Ask(L.T("Gimbo Covery startet zum Wiederherstellen neu. Der bisherige Stand bleibt als settings.vor-wiederherstellung.json erhalten.",
                            "Gimbo Covery restarts to restore the settings. The current state is kept as settings.vor-wiederherstellung.json."),
                        L.T("Neu starten", "Restart"), L.T("Abbrechen", "Cancel")))
        {
            Store.CancelRestore();
            return;
        }
        App.Restart(saveSettings: false);
    }

    [RelayCommand]
    private void ResetWindow() => (System.Windows.Application.Current.MainWindow as MainWindow)?.ResetPlace();

    public IReadOnlyList<ChangelogEntry> ChangelogNow { get; } = [.. Changelog.Load(L.German).Take(1)];
    public IReadOnlyList<ChangelogEntry> ChangelogEarlier { get; } = [.. Changelog.Load(L.German).Skip(1)];
    public string ChangelogNowTitle => L.T("Neuerungen in ", "What's new in ") + App.VersionText;
    public string ChangelogEarlierTitle => L.T("Frühere Versionen", "Earlier versions") + " · " + ChangelogEarlier.Count;

    [RelayCommand]
    private static void OpenProject() => Shell.Open("https://github.com/Hiarni/Gimbo-Covery");

    [ObservableProperty]
    private string _updateText = "";

    private AppRelease? _release;
    private string _toldVersion = "";

    /// <summary>0 Allgemein, 1 Suche, 2 Update, 3 Über; nicht gespeichert.</summary>
    [ObservableProperty] private int _settingsTab;

    private void ShowUpdate()
    {
        SettingsTab = 2;
        Page = "settings";
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateNewsTitle), nameof(UpdateNews), nameof(HasUpdateNews))]
    private bool _updateReady;

    public string UpdateNewsTitle => L.T("Neuerungen in ", "What's new in ") + _release?.VersionText;
    public string[] UpdateNews => _release?.News ?? [];
    public bool HasUpdateNews => UpdateReady && UpdateNews.Length > 0;

    /// <summary>Beim Start und stündlich aufgerufen; sucht höchstens alle 6 Stunden.</summary>
    public async Task CheckUpdateAutoAsync()
    {
        if (App.Demo is not null || Settings.Updates == UpdateMode.Manual) return;
        if (DateTime.Now - Settings.LastUpdateCheck >= TimeSpan.FromHours(6)) await CheckUpdate();
        // auch ein Update einspielen, das auf einen Vorgang oder Dialog warten musste
        InstallIfAutomatic();
    }

    public void InstallIfAutomatic()
    {
        // nicht bei offenem Dialog, laufendem Vorgang oder Funden: der Neustart verwürfe sie
        if (Settings.Updates == UpdateMode.Automatic && UpdateReady && _release?.Signed == true && Jobs.Count == 0 && Found.Count == 0 && !_installing
            && !System.Windows.Interop.ComponentDispatcher.IsThreadModal)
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
            // bleibt true, wenn auf eine gefundene Version eine noch neuere folgt
            OnPropertyChanged(nameof(UpdateNewsTitle));
            OnPropertyChanged(nameof(UpdateNews));
            OnPropertyChanged(nameof(HasUpdateNews));
            UpdateText = _release is null ? L.T("Aktuell.", "Up to date.") : L.T($"Version {_release.VersionText} ist da.", $"Version {_release.VersionText} is available.");
            if (_release is null || Settings.Updates == UpdateMode.Automatic) return;
            Show(UpdateText + L.T(" Einstellungen → Update.", " Settings → Update."));
            // alle 6 Stunden gesucht, aber je Version nur einmal gemeldet
            if (_toldVersion == _release.VersionText) return;
            _toldVersion = _release.VersionText;
            UpdateFound?.Invoke(new Note(L.T($"Version {_release.VersionText} ist da", $"Version {_release.VersionText} is available"), InstalledText, Tone.Info, SymbolRegular.ArrowSync24,
                L.T("Ansehen", "View"), ShowUpdate));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            UpdateText = ex.Message;
        }
    }

    [RelayCommand]
    private async Task InstallUpdate()
    {
        if (_release is null || Environment.ProcessPath is not { } exe || _installing || Waiting() || !MayDrop(L.T("Aktualisieren", "Update"))) return;
        _installing = true;
        Job? job = null;
        try
        {
            UpdateText = L.T("Lädt …", "Downloading …");
            job = StartJob(L.T($"Lädt das Update {_release.Version}", $"Downloading update {_release.Version}"), "Update", SymbolRegular.ArrowDownload24);
            using var http = AppUpdate.CreateClient();
            var fresh = await AppUpdate.PrepareAsync(http, _release, exe, new Progress<double>(p =>
            {
                UpdateText = L.T($"Lädt … {p:P0}", $"Downloading … {p:P0}");
                job.Update(p, $"{p * 100:0} %", "GitHub");
            }));
            AppUpdate.Swap(exe, fresh);
            App.Restart(saveSettings: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            UpdateText = ex.Message;
            Show(L.T("Update gescheitert: ", "Update failed: ") + ex.Message, Tone.Error);
        }
        finally
        {
            _installing = false;
            job?.End();
        }
    }
}
