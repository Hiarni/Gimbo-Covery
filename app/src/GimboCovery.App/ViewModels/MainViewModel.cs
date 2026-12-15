using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Audio;
using GimboCovery.Core.Rename;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

/// <summary>Ein Ansichtsmodell für alle Seiten: geladene Titel, Auswahl, Tags, Umbenennen, Konvertieren, Einstellungen.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    public SettingsStore Store { get; }
    public AppSettings Settings { get; }

    public ObservableCollection<TrackRow> Tracks { get; } = [];

    /// <summary>Laufende Vorgänge; jede Seite zeigt sie als Fortschrittskarte, die Taskleiste den ersten.</summary>
    public ObservableCollection<Job> Jobs { get; } = [];

    public System.Windows.Shell.TaskbarItemProgressState TaskbarState =>
        Jobs.Count > 0 ? System.Windows.Shell.TaskbarItemProgressState.Normal : System.Windows.Shell.TaskbarItemProgressState.None;

    public double TaskbarValue => Jobs.FirstOrDefault()?.Value ?? 0;

    public Job StartJob(string title, Wpf.Ui.Controls.SymbolRegular icon, Action? cancel = null) => Job.Start(Jobs, title, icon, cancel);

    /// <summary>
    /// Ein Vorgang nach dem anderen: Umwandeln, Speichern, Umbenennen, Taggen und Updates greifen auf dieselben Dateien zu.
    /// Läuft schon etwas, Hinweis und true.
    /// </summary>
    public bool Waiting()
    {
        if (Jobs.Count == 0 && !Online) return false;
        Show(Jobs.FirstOrDefault() is { } j ? L.T($"Bitte warten, bis „{j.Title}“ fertig ist.", $"Please wait until “{j.Title}” is done.")
                                           : L.T("Bitte warten, bis die Online-Suche fertig ist.", "Please wait until the online search is done."), InfoBarSeverity.Warning);
        return true;
    }
    public ICollectionView TracksView { get; }

    /// <summary>Zuletzt geladener Ordner: Grundlage für Umbenennen und die Ordnerstruktur beim Konvertieren.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private string _root = "";

    [ObservableProperty]
    private string _search = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private bool _busy;

    [ObservableProperty]
    private string _notice = "";

    [ObservableProperty]
    private InfoBarSeverity _noticeSeverity = InfoBarSeverity.Informational;

    [ObservableProperty]
    private bool _noticeOpen;

    private readonly DispatcherTimer _noticeTimer = new();
    private readonly DispatcherTimer _countsTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };

    private void CountsLater()
    {
        _countsTimer.Stop();
        _countsTimer.Start();
    }

    public MainViewModel(SettingsStore store, AppSettings settings)
    {
        Store = store;
        Settings = settings;
        TracksView = CollectionViewSource.GetDefaultView(Tracks);
        TracksView.Filter = o => o is TrackRow r && r.Matches(Search.Trim()) && FilterOk(r);
        // Zähler der Filter gebündelt neu rechnen: beim Laden kommt jede Zeile einzeln
        _countsTimer.Tick += (_, _) =>
        {
            _countsTimer.Stop();
            UpdateCounts();
            if (LibFilter != "All") TracksView.Refresh();
        };
        Jobs.CollectionChanged += (_, e) =>
        {
            foreach (Job j in e.NewItems ?? Array.Empty<Job>())
                j.PropertyChanged += (_, p) => { if (p.PropertyName == nameof(Job.Value)) OnPropertyChanged(nameof(TaskbarValue)); };
            OnPropertyChanged(nameof(TaskbarState));
            OnPropertyChanged(nameof(TaskbarValue));
        };
        Tracks.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(HasTracks));
            CountsLater();
        };
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            NoticeOpen = false;
        };
        RenameSource = new FileSource(this, p => Settings.RenamePaths = p);
        ConvertSource = new FileSource(this, p => Settings.ConvertPaths = p);
        RenameSource.Changed += RefreshRename;
        ConvertSource.Changed += RefreshConvert;
        RenameSource.CheckedChanged += UpdateRenameSummary;
        ConvertSource.CheckedChanged += UpdateConvertSummary;
        _target = settings.Target;
        _renamePattern = settings.RenamePattern == Renamer.DefaultPattern ? Renamer.Localize(Renamer.DefaultPattern) : settings.RenamePattern;
        LoadTemplates();
        CanUndoRename = Core.Rename.Renamer.LoadJournal(store.RenameJournal) is not null;
    }

    public bool HasTracks => Tracks.Count > 0;

    public string Summary => Busy ? L.T("Lädt …", "Loading …")
        : Tracks.Count == 0 ? L.T("Ordner oder Dateien laden oder hierher ziehen.", "Load or drop a folder or files.")
        : $"{(Root.Length > 0 ? Root + " · " : "")}{L.T($"{Tracks.Count} Titel", $"{Tracks.Count} tracks")}"
          + (Tracks.Count(t => t.Untagged) is > 0 and var n ? L.T($" · {n} ohne Tags", $" · {n} untagged") : "");

    partial void OnSearchChanged(string value) => TracksView.Refresh();

    /// <summary>Hinweisleiste: schließt sich nach 10 s, Fehler nach 20 s (wie Gimbo Bench).</summary>
    /// <param name="sticky">Bleibt stehen, bis die nächste Meldung kommt (Fortschritt).</param>
    public void Show(string text, InfoBarSeverity severity = InfoBarSeverity.Informational, bool sticky = false)
    {
        Notice = text;
        NoticeSeverity = severity;
        NoticeOpen = true;
        _noticeTimer.Stop();
        if (sticky) return;
        _noticeTimer.Interval = TimeSpan.FromSeconds(severity == InfoBarSeverity.Error ? 20 : 10);
        _noticeTimer.Start();
    }

    public void SaveSettings()
    {
        if (!Store.TrySave(Settings)) Show(L.T("Einstellungen nicht gespeichert: ", "Settings not saved: ") + Store.LastSaveError, InfoBarSeverity.Error);
    }

    [RelayCommand]
    private async Task OpenFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = L.T("Ordner mit Musik wählen", "Choose a music folder"),
            InitialDirectory = Directory.Exists(Settings.LastFolder) ? Settings.LastFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        };
        if (dlg.ShowDialog() == true) await LoadAsync([dlg.FolderName], replace: true);
    }

    [RelayCommand]
    private async Task AddFiles()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Musikdateien hinzufügen", "Add music files"),
            Multiselect = true,
            Filter = L.T("Musik", "Music") + "|" + string.Join(";", Codecs.Extensions.Select(e => "*" + e)),
        };
        if (dlg.ShowDialog() == true) await LoadAsync(dlg.FileNames, replace: false);
    }

    [RelayCommand]
    private async Task Reload()
    {
        if (Root.Length > 0) await LoadAsync([Root], replace: true);
        else await LoadAsync(Tracks.Select(t => t.Info.Path).ToList(), replace: true);
    }

    /// <summary>Lädt Ordner (mit Unterordnern) und Dateien. Ein einzelner Ordner wird zur Grundlage fürs Umbenennen.</summary>
    public async Task LoadAsync(IReadOnlyList<string> paths, bool replace, bool restoring = false)
    {
        if (Busy) return;
        Busy = true;
        try
        {
            var folders = paths.Where(Directory.Exists).ToList();
            var (rows, unreadable) = await ReadAsync(paths);
            if (replace) Tracks.Clear();
            var known = Tracks.Select(t => t.Info.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows.Where(r => known.Add(r.Info.Path))) Tracks.Add(r);
            // beim Wiederherstellen nicht speichern: abgesteckte Laufwerke fehlen in paths und blieben sonst für immer weg
            if (!restoring)
            {
                Settings.LibraryPaths = replace ? [.. paths] : [.. Settings.LibraryPaths.Union(paths, StringComparer.OrdinalIgnoreCase)];
                SaveSettings();
            }
            if (folders.Count == 1 && (replace || Root.Length == 0))
            {
                Root = folders[0];
                Settings.LastFolder = folders[0];
                Remember(folders[0]);
                SaveSettings();
            }
            else if (replace)
            {
                Root = Tracks.Count > 0 ? CommonFolder(Tracks.Select(t => t.Info.Path)) : "";
            }
            ReportRead(rows.Length, unreadable);
            if (rows.Length > 0 && Settings.AutoTagOnLoad && !restoring && App.Demo is null) _ = AutoTagAsync(rows);
        }
        finally
        {
            Busy = false;
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Ordner (mit Unterordnern) und Dateien einlesen, sortiert nach Pfad; Zahl der unlesbaren Dateien dazu.</summary>
    public static Task<(TrackRow[] Rows, int Unreadable)> ReadAsync(IReadOnlyList<string> paths) => Task.Run(() =>
    {
        var files = paths.Where(File.Exists).Where(Codecs.IsAudio)
            .Concat(paths.Where(Directory.Exists).SelectMany(SafeEnumerate))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var list = new TrackRow[files.Count];
        Parallel.For(0, files.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            var info = TagIo.TryRead(files[i], out var err);
            list[i] = new TrackRow(info, err);
        });
        return (list, list.Count(r => r.Error is not null));
    });

    public void ReportRead(int rows, int unreadable)
    {
        if (rows == 0) Show(L.T("Keine Musikdateien gefunden.", "No music files found."), InfoBarSeverity.Warning);
        else if (unreadable > 0) Show(L.T($"{unreadable} Dateien ließen sich nicht lesen (beschädigt oder unbekanntes Format).", $"{unreadable} files could not be read (damaged or unknown format)."), InfoBarSeverity.Warning);
    }

    private static IEnumerable<string> SafeEnumerate(string dir)
    {
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        foreach (var f in Directory.EnumerateFiles(dir, "*", opts))
        {
            if (!IsGimboTemp(f))
            {
                if (Codecs.IsAudio(f)) yield return f;
                continue;
            }
            // Zwischendatei vom Speichern (Lied.mp3.gimbo-xxxxxxxx.tmp) oder Umwandeln (Lied.gimbo-xxxxxxxx.opus): nie laden.
            // Ist sie älter als eine Stunde, blieb sie nach einem Absturz liegen und wird weggeräumt; jüngere schreibt gerade jemand.
            // Beide Zeiten: eine frische Kopie beim Speichern trägt das alte Änderungsdatum des Lieds, aber ein neues Erstelldatum.
            var old = DateTime.UtcNow.AddHours(-1);
            try { if (File.GetLastWriteTimeUtc(f) < old && File.GetCreationTimeUtc(f) < old) File.Delete(f); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static bool IsGimboTemp(string path) => GimboTemp().IsMatch(Path.GetFileName(path));

    [System.Text.RegularExpressions.GeneratedRegex(@"\.gimbo-[0-9a-f]{8}\.[A-Za-z0-9]+$")]
    private static partial System.Text.RegularExpressions.Regex GimboTemp();

    public static string CommonFolder(IEnumerable<string> files)
    {
        var dirs = files.Select(f => Path.GetDirectoryName(f) ?? "").ToList();
        var common = dirs[0];
        foreach (var d in dirs)
            while (common.Length > 0 && !(d + "\\").StartsWith(common.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                common = Path.GetDirectoryName(common) ?? "";
        return common;
    }

    /// <summary>Datei neu lesen; dieselbe Datei in Bibliothek, Umbenennen und Konvertieren gleich mit, damit alle Listen stimmen.</summary>
    private void Refresh(TrackRow row, string? newPath = null)
    {
        var old = row.Info.Path;
        var info = TagIo.TryRead(newPath ?? old, out var err);
        foreach (var r in Tracks.Concat(RenameSource.Rows).Concat(ConvertSource.Rows).Append(row)
                     .Where(r => string.Equals(r.Info.Path, old, StringComparison.OrdinalIgnoreCase)))
        {
            r.Info = info;
            r.Error = err;
        }
        CountsLater();
    }

    /// <summary>Viele Dateien nach dem Schreiben neu lesen: im Hintergrund lesen, dann alle Listen in einem Durchgang abgleichen
    /// (Zeile für Zeile über <see cref="Refresh"/> hinge die Oberfläche bei tausenden Dateien).</summary>
    private async Task RefreshAsync(IReadOnlyCollection<TrackRow> rows)
    {
        var paths = rows.Select(r => r.Info.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var read = await Task.Run(() => paths.ToDictionary(p => p, p => (Info: TagIo.TryRead(p, out var e), Err: e), StringComparer.OrdinalIgnoreCase));
        foreach (var r in Tracks.Concat(RenameSource.Rows).Concat(ConvertSource.Rows).Concat(rows))
            if (read.TryGetValue(r.Info.Path, out var x))
            {
                r.Info = x.Info;
                r.Error = x.Err;
            }
        CountsLater();
    }
}
