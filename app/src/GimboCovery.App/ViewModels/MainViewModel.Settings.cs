using System.Diagnostics;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Audio;
using GimboCovery.Core.Media;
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

    public static List<Choice> OpusChoices { get; } = new[] { 96, 128, 160, 192, 256 }.Select(k => new Choice($"{k} kbit/s", k)).ToList();
    public static List<Choice> AacChoices { get; } = new[] { 128, 192, 256, 320 }.Select(k => new Choice($"{k} kbit/s", k)).ToList();

    /// <summary>MP3: negative Werte = VBR-Stufe (−1 = V0 …), positive = feste Bitrate.</summary>
    public static List<Choice> Mp3Choices { get; } =
        [new(L.T("V0, variabel (ca. 245 kbit/s)", "V0, variable (about 245 kbit/s)"), -1), new(L.T("V2, variabel (ca. 190 kbit/s)", "V2, variable (about 190 kbit/s)"), -3),
         new("320 kbit/s", 320), new("256 kbit/s", 256), new("192 kbit/s", 192)];

    public static List<Choice> CoverChoices { get; } =
        [new(L.T("500 × 500 (sehr alte Geräte)", "500 × 500 (very old devices)"), 500), new(L.T("600 × 600 (jedes Gerät, empfohlen)", "600 × 600 (every device, recommended)"), 600),
         new(L.T("1000 × 1000 (neuere Geräte)", "1000 × 1000 (newer devices)"), 1000), new(L.T("1200 × 1200 (Handy, PC, Fernseher)", "1200 × 1200 (phone, PC, TV)"), 1200)];

    public static List<Choice> ParallelChoices { get; } = Enumerable.Range(1, Math.Min(16, Environment.ProcessorCount)).Select(i => new Choice(i.ToString(), i)).ToList();

    public static List<Choice> OutputChoices { get; } =
        [new(L.T("Neben der Quelle, Unterordner je Format", "Next to the source, subfolder per format"), (int)OutputMode.SubFolder),
         new(L.T("Neben der Quelle", "Next to the source"), (int)OutputMode.SameFolder),
         new(L.T("Quelle ersetzen (alte Datei in den Papierkorb)", "Replace the source (old file to the recycle bin)"), (int)OutputMode.Replace),
         new(L.T("Eigener Ordner (gleiche Ordnerstruktur)", "Own folder (same folder structure)"), (int)OutputMode.Folder)];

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

    public int OpusValue { get => Settings.OpusKbps; set => Set(() => Settings.OpusKbps = value); }
    public int AacValue { get => Settings.AacKbps; set => Set(() => Settings.AacKbps = value); }
    public int CoverValue { get => Settings.CoverSize; set => Set(() => Settings.CoverSize = value); }
    public int ParallelValue { get => Settings.Parallel; set => Set(() => Settings.Parallel = value); }

    public int Mp3Value
    {
        get => Settings.Mp3Kbps > 0 ? Settings.Mp3Kbps : -1 - Settings.Mp3Vbr;
        set => Set(() =>
        {
            Settings.Mp3Kbps = value > 0 ? value : 0;
            Settings.Mp3Vbr = value > 0 ? 0 : -1 - value;
        });
    }

    public int OutputValue
    {
        get => (int)Settings.OutputMode;
        set
        {
            Set(() => Settings.OutputMode = (OutputMode)value, nameof(IsOwnFolder), nameof(OutputValue));
            if (IsOwnFolder && Settings.OutputFolder.Length == 0) PickOutputFolder();
        }
    }

    public bool IsOwnFolder => Settings.OutputMode == OutputMode.Folder;

    public string OutputFolder
    {
        get => Settings.OutputFolder;
        set => Set(() => Settings.OutputFolder = value.Trim());
    }

    public bool ConvertLossy { get => Settings.ConvertLossy; set => Set(() => Settings.ConvertLossy = value, nameof(ConvertLossy)); }
    public bool NormalizeOnConvert { get => Settings.NormalizeOnConvert; set => Set(() => Settings.NormalizeOnConvert = value, nameof(NormalizeOnConvert)); }
    public bool LyricsSynced { get => Settings.LyricsSynced; set => Set(() => Settings.LyricsSynced = value, nameof(LyricsSynced)); }
    public static List<Choice> UpdateChoices { get; } =
        [new(L.T("Nur per Knopf", "Only on request"), (int)UpdateMode.Manual),
         new(L.T("Suchen und Bescheid geben", "Check and notify"), (int)UpdateMode.Notify),
         new(L.T("Automatisch installieren", "Install automatically"), (int)UpdateMode.Automatic)];

    public int UpdateValue { get => (int)Settings.Updates; set => Set(() => Settings.Updates = (UpdateMode)value); }

    public bool StartWithWindows { get => Settings.StartWithWindows; set => Set(() => Settings.StartWithWindows = value, nameof(StartWithWindows)); }
    public bool StartMinimized { get => Settings.StartMinimized; set => Set(() => Settings.StartMinimized = value); }
    public bool ShowTrayIcon { get => Settings.ShowTrayIcon; set => Set(() => Settings.ShowTrayIcon = value, nameof(ShowTrayIcon)); }
    public bool MinimizeToTray { get => Settings.MinimizeToTray; set => Set(() => Settings.MinimizeToTray = value); }
    public bool CloseToTray { get => Settings.CloseToTray; set => Set(() => Settings.CloseToTray = value); }
    public bool AutoTagOnLoad { get => Settings.AutoTagOnLoad; set => Set(() => Settings.AutoTagOnLoad = value); }
    public bool AutoCover { get => Settings.AutoCover; set => Set(() => Settings.AutoCover = value); }
    public bool ReopenLast { get => Settings.ReopenLast; set => Set(() => Settings.ReopenLast = value); }

    /// <summary>Infobereich und Autostart wirken lassen (App hört darauf).</summary>
    public event Action? ShellSettingsChanged;

    private void Set(Action change, params string[] also)
    {
        change();
        SaveSettings();
        foreach (var p in also) OnPropertyChanged(p);
        ShellSettingsChanged?.Invoke();
        OnPropertyChanged(nameof(TargetHint));
        OnPropertyChanged(nameof(OutputText));
        if (!Converting && ConvertRows.Count > 0) RefreshConvert();
    }

    [RelayCommand]
    private void PickOutputFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Zielordner für umgewandelte Dateien", "Target folder for converted files") };
        if (App.Demo is not null) return;
        if (Settings.OutputFolder.Length > 0 && Directory.Exists(Settings.OutputFolder)) dlg.InitialDirectory = Settings.OutputFolder;
        if (dlg.ShowDialog() != true) return;
        OutputFolder = dlg.FolderName;
        OnPropertyChanged(nameof(OutputFolder));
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
    private bool _updateReady;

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
        // nicht, solange ein Dialog offen ist (Prüffenster, Rückfrage, Suche): der Neustart verwürfe, was dort wartet
        if (Settings.Updates == UpdateMode.Automatic && UpdateReady && Jobs.Count == 0 && !Online && !_installing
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
            if (_release is not null && Settings.Updates != UpdateMode.Automatic) Show(UpdateText + L.T(" Einstellungen → Daten und Info → Aktualisieren.", " Settings → Data and info → Update."));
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
