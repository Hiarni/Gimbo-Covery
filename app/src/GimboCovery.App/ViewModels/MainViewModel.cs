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

public enum Tone
{
    Info,
    Ok,
    Warn,
    Error,
}

/// <summary>Benachrichtigung unten rechts; App zeigt sie nur, wenn das Fenster nicht im Vordergrund ist.</summary>
public sealed record Note(string Title, string Text, Tone Tone, SymbolRegular Icon, string? ActionText = null, Action? Action = null, bool OpensWindow = true);

/// <summary>Ein Ansichtsmodell für alle Seiten.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    public SettingsStore Store { get; }
    public AppSettings Settings { get; }

    public ObservableCollection<Job> Jobs { get; } = [];

    public System.Windows.Shell.TaskbarItemProgressState TaskbarState =>
        Jobs.Count > 0 ? System.Windows.Shell.TaskbarItemProgressState.Normal : System.Windows.Shell.TaskbarItemProgressState.None;

    public double TaskbarValue => Jobs.FirstOrDefault()?.Value ?? 0;

    /// <summary>Es läuft immer nur einer, siehe <see cref="Waiting"/>.</summary>
    public Job? CurrentJob => Jobs.FirstOrDefault();

    public Job StartJob(string title, string brief, SymbolRegular icon, Action? cancel = null) => Job.Start(Jobs, title, brief, icon, cancel);

    /// <summary>Nur ein Vorgang zur Zeit, alle lesen dieselben Laufwerke; läuft schon etwas: Hinweis und true.</summary>
    public bool Waiting()
    {
        if (Jobs.FirstOrDefault() is not { } j) return false;
        Show(L.T($"Bitte warten, bis „{j.Title}“ fertig ist.", $"Please wait until “{j.Title}” is done."), Tone.Warn);
        return true;
    }

    /// <summary>Leer: kein Hinweis.</summary>
    [ObservableProperty] private string _notice = "";
    /// <summary>Farbe des Punkts als Name einer Ressource.</summary>
    [ObservableProperty] private string _noticeTint = "AccentGrad";

    private readonly DispatcherTimer _noticeTimer = new();

    /// <summary>home, drives, phone, found, image oder settings.</summary>
    [ObservableProperty] private string _page = "home";

    [RelayCommand]
    private void Navigate(string page) => Page = page;

    /// <summary>Etwas ist fertig oder gescheitert (nicht: vom Benutzer abgebrochen); <c>true</c>, wenn es lange gedauert hat.</summary>
    public event Action<Note, bool>? Finished;
    public event Action<Note>? UpdateFound;

    private void Finish(Job job, string title, string text, Tone tone, string? actionText = null, Action? action = null, bool opensWindow = true) =>
        Finished?.Invoke(new Note(title, text, tone, tone == Tone.Error ? SymbolRegular.Warning24 : job.Icon, actionText, action, opensWindow), job.Duration >= TimeSpan.FromSeconds(30));

    public MainViewModel(SettingsStore store, AppSettings settings)
    {
        Store = store;
        Settings = settings;
        Jobs.CollectionChanged += (_, e) =>
        {
            foreach (Job j in e.NewItems ?? Array.Empty<Job>())
                j.PropertyChanged += (_, p) =>
                {
                    if (p.PropertyName == nameof(Job.Value)) OnPropertyChanged(nameof(TaskbarValue));
                    if (p.PropertyName is nameof(Job.Value) or nameof(Job.Count)) Ring();
                };
            OnPropertyChanged(nameof(TaskbarState));
            OnPropertyChanged(nameof(TaskbarValue));
            OnPropertyChanged(nameof(Busy));
            OnPropertyChanged(nameof(CurrentJob));
            Ring();
        };
        Sources.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HomeDrives));
            OnPropertyChanged(nameof(DriveCount));
        };
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            Notice = "";
        };
        InitResults();
    }

    public bool Busy => Jobs.Count > 0;

    public void Show(string text, Tone tone = Tone.Info, bool sticky = false)
    {
        Notice = text;
        NoticeTint = tone switch { Tone.Ok => "OkBrush", Tone.Warn => "WarnBrush", Tone.Error => "ErrBrush", _ => "AccentGrad" };
        _noticeTimer.Stop();
        if (sticky) return;
        _noticeTimer.Interval = TimeSpan.FromSeconds(tone == Tone.Error ? 20 : 10);
        _noticeTimer.Start();
    }

    [RelayCommand]
    private void CloseNotice() => Notice = "";

    public void SaveSettings()
    {
        if (!Store.TrySave(Settings)) Show(L.T("Einstellungen nicht gespeichert: ", "Settings not saved: ") + Store.LastSaveError, Tone.Error);
    }

    public ObservableCollection<SourceRow> Sources { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSource), nameof(SourceHint), nameof(CanQuick), nameof(CanImage), nameof(ImageNeeds))]
    private SourceRow? _source;

    public bool HasSource => Source is not null;

    /// <summary>Schnellsuche braucht ein Dateisystem.</summary>
    public bool CanQuick => Source is { IsWhole: false };

    /// <summary>Von einem Abbild noch ein Abbild anzulegen bringt nichts.</summary>
    public bool CanImage => Source is { Kind: not SourceKind.Image };
    public string ImageNeeds => CanImage ? Source!.SizeText : "–";

    public string SourceHint => Source switch
    {
        null => L.T("Links ein Laufwerk wählen.", "Choose a drive on the left."),
        { TrimWarning: true } => L.T("SSD mit TRIM: Windows leert gelöschte Bereiche meist sofort. Papierkorb und Schattenkopien helfen trotzdem, die Suche nach gelöschten Dateien findet oft nur noch Namen.",
                                     "SSD with TRIM: Windows usually wipes deleted areas right away. The recycle bin and shadow copies still help; the search for deleted files often finds only names."),
        { IsWhole: true } => L.T("Ganzer Datenträger: nur die Tiefensuche, sie durchsucht jeden Sektor, auch verlorene und formatierte Partitionen.",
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
        var keep = Source;
        var images = Sources.Where(s => s.ImageFile is not null).ToList();
        Sources.Clear();
        foreach (var i in images) Sources.Add(i);
        foreach (var d in disks)
        {
            Sources.Add(new SourceRow
            {
                Kind = SourceKind.Disk,
                Title = d.Model.Length > 0 ? d.Model : L.T($"Datenträger {d.Number}", $"Disk {d.Number}"),
                Detail = string.Join(" · ", new[] { d.Bus, d.Ssd switch { true => "SSD", false => "HDD", _ => "" }, d.Removable ? L.T("Wechseldatenträger", "removable") : "" }.Where(s => s.Length > 0)),
                Open = () => FileDevice.Open(d.Path),
                Disks = [d.Number],
                IsWhole = true,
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
                    Disks = v.Disks,
                    Offset = v.Offset,
                    Fs = v.Fs,
                    Size = v.Size,
                    TrimWarning = d.Ssd == true && d.Trim,
                });
        }
        Source = keep is null ? null : Sources.FirstOrDefault(s => s == keep) ?? Sources.FirstOrDefault(keep.IsSame);
        if (!IsAdmin) Show(L.T("Ohne Administratorrechte lassen sich Laufwerke nicht direkt lesen. Gimbo Covery bitte als Administrator starten.",
                               "Without administrator rights, drives cannot be read directly. Please start Gimbo Covery as administrator."), Tone.Warn, sticky: true);
    }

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
                ImageFile = path,
                IsWhole = parts.Count > 0,
                Fs = parts.Count == 0 ? Partitions.Detect(dev) : FsType.Unknown,
                Size = dev.Length,
            };
            foreach (var old in Sources.Where(s => path.Equals(s.ImageFile, StringComparison.OrdinalIgnoreCase)).ToList()) Sources.Remove(old);
            Sources.Insert(0, first);
            int at = 1;
            foreach (var p in parts)
                Sources.Insert(at++, new SourceRow
                {
                    Kind = SourceKind.Volume,
                    Title = $"{name} · {L.T("Partition", "Partition")} {p.Index}",
                    Detail = p.Kind,
                    Open = () => new SliceDevice(FileDevice.Open(path), p.Offset, p.Length, owns: true),
                    ImageFile = path,
                    Offset = p.Offset,
                    Fs = Partitions.Detect(dev.Slice(p.Offset, p.Length)),
                    Size = p.Length,
                });
            Source = parts.Count == 0 ? first : Sources.Skip(1).Take(parts.Count).MaxBy(s => s.Size);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, Tone.Error);
        }
    }

    private CancellationTokenSource? _scanCts;

    [ObservableProperty] private string _resultsTitle = "";
    /// <summary>Datenträger der Funde; Retten dorthin wird verhindert.</summary>
    public int[] ResultsDisks { get; private set; } = [];

    [RelayCommand]
    private Task QuickScan() => ScanAsync(deep: false);

    [RelayCommand]
    private Task DeepScan() => ScanAsync(deep: true);

    private async Task ScanAsync(bool deep)
    {
        if (Source is not { } src || Waiting()) return;
        if (!deep && !CanQuick || !MayDrop(L.T("Neu suchen", "Search again"))) return;
        var title = (deep ? L.T("Tiefensuche", "Deep scan") : L.T("Schnellsuche", "Quick scan")) + " · " + src.Title;
        _scanCts = new CancellationTokenSource();
        var job = StartJob(title, deep ? L.T("Tiefensuche", "Deep scan") : L.T("Schnellsuche", "Quick scan"), deep ? SymbolRegular.ScanText24 : SymbolRegular.Search24, () => _scanCts.Cancel());
        string stage = "";
        double fraction = 0;
        var ctx = new ScanContext(Enqueue, _scanCts.Token, (f, s) =>
        {
            fraction = f;
            stage = s;
        });
        // gebündelt, die Suche meldet tausende Funde je Sekunde
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        tick.Tick += (_, _) =>
        {
            Flush(all: false);
            job.Update(fraction, L.T($"{Fmt.Count(ctx.Count)} Funde", $"{Fmt.Count(ctx.Count)} found"), stage);
        };
        tick.Start();
        try
        {
            // bleibt offen für Vorschau und Retten; ClearResults schließt es. Erst öffnen: gelingt es nicht, bleiben die alten Funde
            var dev = await Task.Run(src.Open);
            if (ctx.Token.IsCancellationRequested)
            {
                dev.Dispose();
                ctx.Token.ThrowIfCancellationRequested();
            }
            ClearResults();
            _resultsDev = dev;
            ResultsTitle = title;
            ResultsDisks = src.Disks;
            Page = "found";
            await Task.Run(() =>
            {
                if (deep) Scanning.Deep(dev, ctx);
                else Scanning.Quick(dev, src.Root, ctx);
            });
            Flush();
            Show(ctx.Count == 0 ? L.T("Nichts gefunden.", "Nothing found.") + (deep ? "" : L.T(" Die Tiefensuche findet oft noch mehr.", " The deep scan often finds more.")) + BadText(dev.BadBytes)
                                : L.T($"{Fmt.Count(ctx.Count)} Dateien gefunden.", $"{Fmt.Count(ctx.Count)} files found.") + BadText(dev.BadBytes),
                 ctx.Count == 0 ? Tone.Warn : Tone.Ok);
            FinishScan(job);
        }
        catch (OperationCanceledException)
        {
            Flush();
            Show(L.T($"Abgebrochen. {Fmt.Count(ctx.Count)} Funde bis hierher.", $"Cancelled. {Fmt.Count(ctx.Count)} found so far."), Tone.Warn);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Flush();
            Finish(job, L.T("Suche gescheitert", "Scan failed"), ex.Message, Tone.Error);
            Show((ex is UnauthorizedAccessException ? L.T("Kein Zugriff (Administratorrechte?): ", "No access (administrator rights?): ") : "") + ex.Message, Tone.Error);
        }
        finally
        {
            tick.Stop();
            _longScan |= job.Duration >= TimeSpan.FromMinutes(1);
            job.End();
            _scanCts.Dispose();
            _scanCts = null;
        }
    }

    private void FinishScan(Job job) => Finish(job, L.T("Suche fertig", "Scan finished"),
        Found.Count == 0 ? L.T("Nichts gefunden", "Nothing found") : L.T($"{FoundText} Dateien gefunden, {Fmt.Count(GoodCount)} mit guten Chancen", $"{FoundText} files found, {Fmt.Count(GoodCount)} with good chances"),
        Found.Count == 0 ? Tone.Warn : Tone.Ok, L.T("Funde ansehen", "View found files"), () => Page = "found");

    private BlockDevice? _resultsDev;

    private static string BadText(long bad) => bad == 0 ? "" : L.T($" {Fmt.Bytes(bad)} waren unlesbar: das Laufwerk ist beschädigt, erst ein Abbild anlegen und daraus retten.",
                                                                  $" {Fmt.Bytes(bad)} were unreadable: the drive is damaged; create an image first and recover from it.");
}
