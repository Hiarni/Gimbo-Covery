using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Settings;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

/// <summary>Ein Ansichtsmodell für alle Seiten: Laufwerke, Suche, Funde, Retten, Abbild, Handy, Einstellungen.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    public SettingsStore Store { get; }
    public AppSettings Settings { get; }

    /// <summary>Laufende Vorgänge; jede Seite zeigt sie als Fortschrittskarte, die Taskleiste den ersten.</summary>
    public ObservableCollection<Job> Jobs { get; } = [];

    public System.Windows.Shell.TaskbarItemProgressState TaskbarState =>
        Jobs.Count > 0 ? System.Windows.Shell.TaskbarItemProgressState.Normal : System.Windows.Shell.TaskbarItemProgressState.None;

    public double TaskbarValue => Jobs.FirstOrDefault()?.Value ?? 0;

    public Job StartJob(string title, SymbolRegular icon, Action? cancel = null) => Job.Start(Jobs, title, icon, cancel);

    /// <summary>Ein Vorgang nach dem anderen (Suche, Retten, Abbild lesen dieselben Laufwerke). Läuft schon etwas, Hinweis und true.</summary>
    public bool Waiting()
    {
        if (Jobs.FirstOrDefault() is not { } j) return false;
        Show(L.T($"Bitte warten, bis „{j.Title}“ fertig ist.", $"Please wait until “{j.Title}” is done."), InfoBarSeverity.Warning);
        return true;
    }

    [ObservableProperty] private string _notice = "";
    [ObservableProperty] private InfoBarSeverity _noticeSeverity = InfoBarSeverity.Informational;
    [ObservableProperty] private bool _noticeOpen;

    private readonly DispatcherTimer _noticeTimer = new();

    /// <summary>Seitenwechsel aus dem Ansichtsmodell (nach dem Start einer Suche zu den Funden).</summary>
    public event Action<Type>? Navigate;

    public MainViewModel(SettingsStore store, AppSettings settings)
    {
        Store = store;
        Settings = settings;
        Jobs.CollectionChanged += (_, e) =>
        {
            foreach (Job j in e.NewItems ?? Array.Empty<Job>())
                j.PropertyChanged += (_, p) => { if (p.PropertyName == nameof(Job.Value)) OnPropertyChanged(nameof(TaskbarValue)); };
            OnPropertyChanged(nameof(TaskbarState));
            OnPropertyChanged(nameof(TaskbarValue));
            OnPropertyChanged(nameof(Busy));
        };
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            NoticeOpen = false;
        };
        InitResults();
    }

    public bool Busy => Jobs.Count > 0;

    /// <summary>Hinweisleiste: schließt sich nach 10 s, Fehler nach 20 s (wie Gimbo Bench).</summary>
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

    // ---------- Laufwerke ----------

    public ObservableCollection<SourceRow> Sources { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSource), nameof(SourceHint), nameof(CanQuick))]
    private SourceRow? _source;

    public bool HasSource => Source is not null;

    /// <summary>Schnellsuche braucht ein Dateisystem (nicht für ganze Datenträger).</summary>
    public bool CanQuick => Source is { Kind: not SourceKind.Disk };

    /// <summary>Was die Auswahl bedeutet: Chancen auf SSDs, Systemlaufwerk, ganzer Datenträger.</summary>
    public string SourceHint => Source switch
    {
        null => L.T("Ein Laufwerk wählen.", "Choose a drive."),
        { TrimWarning: true } => L.T("SSD mit TRIM: Windows leert gelöschte Bereiche meist sofort. Papierkorb und Schattenkopien helfen trotzdem, die Suche nach gelöschten Dateien findet oft nur noch Namen.",
                                     "SSD with TRIM: Windows usually wipes deleted areas right away. The recycle bin and shadow copies still help; the search for deleted files often finds only names."),
        { Kind: SourceKind.Disk } => L.T("Ganzer Datenträger: nur die Tiefensuche, sie durchsucht jeden Sektor, auch verlorene und formatierte Partitionen.",
                                         "Whole disk: deep scan only; it searches every sector, including lost and formatted partitions."),
        { Fs: FsType.Unknown } => L.T("Kein bekanntes Dateisystem (formatiert oder beschädigt): die Tiefensuche findet Dateien an ihrem Inhalt.",
                                      "No known file system (formatted or damaged): the deep scan finds files by their content."),
        _ => L.T("Schnellsuche zuerst: findet gelöschte Dateien mit Namen und Ordnern in Sekunden. Die Tiefensuche danach findet mehr, aber ohne Namen.",
                 "Quick scan first: finds deleted files with names and folders in seconds. The deep scan afterwards finds more, but without names."),
    };

    public bool IsAdmin { get; } = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    [RelayCommand]
    public async Task RefreshDrives()
    {
        if (App.Demo is not null) return;
        var disks = await Task.Run(Drives.List);
        var keep = Source?.Title;
        Sources.Clear();
        foreach (var d in disks)
        {
            Sources.Add(new SourceRow
            {
                Kind = SourceKind.Disk,
                Title = d.Model.Length > 0 ? d.Model : L.T($"Datenträger {d.Number}", $"Disk {d.Number}"),
                Detail = string.Join(" · ", new[] { d.Bus, d.Ssd switch { true => "SSD", false => "HDD", _ => "" }, d.Removable ? L.T("Wechseldatenträger", "removable") : "" }.Where(s => s.Length > 0)),
                Open = () => FileDevice.Open(d.Path),
                DiskNumber = d.Number,
                Size = d.Size,
                TrimWarning = d.Ssd == true && d.Trim,
            });
            foreach (var v in d.Volumes)
                Sources.Add(new SourceRow
                {
                    Kind = SourceKind.Volume,
                    Title = v.Root is { } r ? $"{(v.Label.Length > 0 ? v.Label : L.T("Lokaler Datenträger", "Local disk"))} ({r.TrimEnd('\\')})"
                                            : (v.Label.Length > 0 ? v.Label : L.T("Partition ohne Buchstaben", "Partition without letter")),
                    Detail = v.IsSystem ? L.T("Windows-Laufwerk", "Windows drive") : "",
                    Open = v.Open,
                    Root = v.Root,
                    DiskNumber = d.Number,
                    Fs = v.Fs,
                    Size = v.Size,
                    TrimWarning = d.Ssd == true && d.Trim,
                });
        }
        Source = Sources.FirstOrDefault(s => s.Title == keep);
        if (!IsAdmin) Show(L.T("Ohne Administratorrechte lassen sich Laufwerke nicht direkt lesen. Gimbo Covery bitte als Administrator starten.",
                               "Without administrator rights, drives cannot be read directly. Please start Gimbo Covery as administrator."), InfoBarSeverity.Warning, sticky: true);
    }

    /// <summary>Abbilddatei (.img, .dd, feste .vhd) öffnen: als Quelle mit ihren Partitionen.</summary>
    [RelayCommand]
    private void OpenImage()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Abbild öffnen", "Open image"),
            Filter = L.T("Abbilder", "Images") + "|*.img;*.dd;*.raw;*.bin;*.vhd;*.iso|" + L.T("Alle Dateien", "All files") + "|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        AddImage(dlg.FileName);
    }

    public void AddImage(string path)
    {
        try
        {
            using var dev = FileDevice.Open(path);
            var name = Path.GetFileName(path);
            var parts = Partitions.Read(dev);
            var first = new SourceRow
            {
                Kind = SourceKind.Image,
                Title = name,
                Detail = L.T("Abbild", "Image"),
                Open = () => FileDevice.Open(path),
                Fs = parts.Count == 0 ? Partitions.Detect(dev) : FsType.Unknown,
                Size = dev.Length,
            };
            Sources.Insert(0, first);
            int at = 1;
            foreach (var p in parts)
                Sources.Insert(at++, new SourceRow
                {
                    Kind = SourceKind.Volume,
                    Title = $"{name} · {L.T("Partition", "Partition")} {p.Index}",
                    Detail = p.Kind,
                    Open = () => new OwnedImageSlice(FileDevice.Open(path), p.Offset, p.Length),
                    Fs = Partitions.Detect(dev.Slice(p.Offset, p.Length)),
                    Size = p.Length,
                });
            Source = parts.Count == 1 ? Sources[1] : first;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>Partition einer Abbilddatei, die die Datei beim Schließen mitnimmt.</summary>
    private sealed class OwnedImageSlice(BlockDevice file, long offset, long size) : BlockDevice
    {
        private readonly SliceDevice _s = new(file, offset, size);
        public override long Length => _s.Length;
        public override int ReadAt(long o, Span<byte> d) => _s.ReadAt(o, d);
        public override void Dispose()
        {
            file.Dispose();
            base.Dispose();
        }
    }

    // ---------- Suche ----------

    private CancellationTokenSource? _scanCts;

    /// <summary>Herkunft der Funde: „Schnellsuche auf USB-Stick (E:)“.</summary>
    [ObservableProperty] private string _resultsTitle = "";
    /// <summary>Quelle der Funde (Retten nicht auf denselben Datenträger).</summary>
    public int ResultsDisk { get; private set; } = -1;

    [RelayCommand]
    private Task QuickScan() => ScanAsync(deep: false);

    [RelayCommand]
    private Task DeepScan() => ScanAsync(deep: true);

    private async Task ScanAsync(bool deep)
    {
        if (Source is not { } src || Waiting()) return;
        if (!deep && !CanQuick) return;
        ClearResults();
        ResultsTitle = (deep ? L.T("Tiefensuche", "Deep scan") : L.T("Schnellsuche", "Quick scan")) + " · " + src.Title;
        ResultsDisk = src.DiskNumber;
        Navigate?.Invoke(typeof(Pages.ResultsPage));
        _scanCts = new CancellationTokenSource();
        var job = StartJob(ResultsTitle, deep ? SymbolRegular.ScanText24 : SymbolRegular.Search24, () => _scanCts.Cancel());
        string stage = "";
        double fraction = 0;
        var ctx = new ScanContext(Enqueue, _scanCts.Token, (f, s) =>
        {
            fraction = f;
            stage = s;
        });
        // Fortschritt und Funde gebündelt in die Oberfläche (die Suche meldet tausende in der Sekunde)
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        tick.Tick += (_, _) =>
        {
            Flush();
            job.Update(fraction, L.T($"{ctx.Count:N0} Funde", $"{ctx.Count:N0} found"), stage);
        };
        tick.Start();
        try
        {
            await Task.Run(() =>
            {
                using var dev = src.Open();
                if (deep) Scanning.Deep(dev, ctx);
                else Scanning.Quick(dev, src.Root, ctx);
                if (dev.BadBytes > 0) _badBytes = dev.BadBytes;
            });
            Flush();
            Show(ctx.Count == 0 ? L.T("Nichts gefunden.", "Nothing found.") + (deep ? "" : L.T(" Die Tiefensuche findet oft noch mehr.", " The deep scan often finds more."))
                                : L.T($"{ctx.Count:N0} Dateien gefunden.", $"{ctx.Count:N0} files found.") + BadText(),
                 ctx.Count == 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
        }
        catch (OperationCanceledException)
        {
            Flush();
            Show(L.T($"Abgebrochen. {ctx.Count:N0} Funde bis hierher.", $"Cancelled. {ctx.Count:N0} found so far."), InfoBarSeverity.Warning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Flush();
            Show((ex is UnauthorizedAccessException ? L.T("Kein Zugriff (Administratorrechte?): ", "No access (administrator rights?): ") : "") + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            tick.Stop();
            job.End();
            _scanCts.Dispose();
            _scanCts = null;
        }
    }

    private long _badBytes;

    private string BadText()
    {
        if (_badBytes == 0) return "";
        var t = L.T($" {Fmt.Bytes(_badBytes)} waren unlesbar: das Laufwerk ist beschädigt, erst ein Abbild anlegen und daraus retten.",
                    $" {Fmt.Bytes(_badBytes)} were unreadable: the drive is damaged; create an image first and recover from it.");
        _badBytes = 0;
        return t;
    }
}
