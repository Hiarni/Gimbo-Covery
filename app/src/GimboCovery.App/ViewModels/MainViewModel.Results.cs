using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.App.Services;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

public sealed partial class MainViewModel
{
    public BulkCollection<FoundRow> Found { get; } = [];
    public ICollectionView FoundView { get; private set; } = null!;

    private readonly ConcurrentQueue<FoundFile> _incoming = new();

    /// <summary>„All“ oder ein <see cref="FileKind"/>-Name.</summary>
    [ObservableProperty] private string _kindFilter = "All";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _onlyGood;
    [ObservableProperty] private FoundRow? _current;
    [ObservableProperty] private BitmapSource? _preview;
    [ObservableProperty] private string _previewText = "";

    /// <summary>Alle, dann je Art; Filter der Funde und Karten der Übersicht.</summary>
    public KindStat[] Kinds { get; } =
    [
        new("All", L.T("Alle", "All"), null) { Selected = true },
        new(nameof(FileKind.Photo), L.T("Fotos", "Photos"), "PhotoBrush"),
        new(nameof(FileKind.Video), L.T("Videos", "Videos"), "VideoBrush"),
        new(nameof(FileKind.Music), L.T("Musik", "Music"), "MusicBrush"),
        new(nameof(FileKind.Document), L.T("Dokumente", "Documents"), "DocumentBrush"),
        new(nameof(FileKind.Archive), L.T("Archive", "Archives"), null),
        new(nameof(FileKind.Other), L.T("Andere", "Other"), null),
    ];

    public KindStat[] MainKinds => Kinds[1..5];

    public int GoodCount => Kinds[0].Good;
    public string FoundText => Fmt.Count(Kinds[0].Count);
    public string GoodText => Fmt.Count(GoodCount);
    public double GoodShare => Kinds[0].Share;

    /// <summary>Bei „Alle markieren“ nicht nach jeder Zeile die Summe neu rechnen.</summary>
    private bool _bulkMark;

    public bool HasFound => Found.Count > 0;
    private int MarkedCount => Found.Count(f => f.Marked);
    private string MarkedText => MarkedCount is var n and > 0
        ? L.T($"{Fmt.Count(n)} markiert · {Fmt.Bytes(Found.Where(f => f.Marked).Sum(f => f.Size))}", $"{Fmt.Count(n)} marked · {Fmt.Bytes(Found.Where(f => f.Marked).Sum(f => f.Size))}")
        : L.T("Nichts markiert: Retten nimmt alle angezeigten.", "Nothing marked: recover takes all shown.");

    public string ShownText => L.T($"{Fmt.Count(FoundView.Cast<object>().Count())} angezeigt", $"{Fmt.Count(FoundView.Cast<object>().Count())} shown") + " · " + MarkedText;

    private void InitResults()
    {
        FoundView = CollectionViewSource.GetDefaultView(Found);
        FoundView.Filter = o => o is FoundRow r && Visible(r);
        Found.CollectionChanged += (_, _) => Counts();
    }

    private bool Visible(FoundRow r) =>
        (KindFilter == "All" || r.File.Kind.ToString() == KindFilter)
        && (!OnlyGood || r.File.Chance == Chance.Good)
        && (!Settings.HideEmpty || r.Size > 0)
        && r.Matches(Search.Trim());

    partial void OnKindFilterChanged(string value)
    {
        foreach (var k in Kinds) k.Selected = k.Key == value;
        RefreshView();
    }

    [RelayCommand]
    private void ShowKind(string key)
    {
        KindFilter = key;
        Page = "found";
    }

    partial void OnSearchChanged(string value) => RefreshView();
    partial void OnOnlyGoodChanged(bool value) => RefreshView();

    private void RefreshView()
    {
        FoundView.Refresh();
        SyncAllMarked();
        OnPropertyChanged(nameof(ShownText));
    }

    private void Counts()
    {
        foreach (var k in Kinds) k.Reset();
        foreach (var r in Found)
        {
            if (Settings.HideEmpty && r.Size <= 0) continue;
            Kinds[0].Add(r.File);
            Kinds[Array.FindIndex(Kinds, k => k.Kind == r.File.Kind)].Add(r.File);
        }
        foreach (var k in Kinds) k.Publish();
        foreach (var p in new[] { nameof(HasFound), nameof(FoundText), nameof(GoodText), nameof(GoodShare), nameof(ShownText) }) OnPropertyChanged(p);
        Ring();
    }

    private void Enqueue(FoundFile f) => _incoming.Enqueue(f);

    private DateTime _nextFlush;

    /// <summary>Nur im UI-Thread aufrufen. Ohne <paramref name="all"/> seltener, je länger die Liste ist: sie baut sich jedes Mal neu auf.</summary>
    private void Flush(bool all = true)
    {
        if (_incoming.IsEmpty || !all && DateTime.UtcNow < _nextFlush) return;
        var rows = new List<FoundRow>();
        while (_incoming.TryDequeue(out var f))
        {
            var row = new FoundRow(f);
            row.PropertyChanged += (_, e) => { if (!_bulkMark && e.PropertyName == nameof(FoundRow.Marked)) MarksChanged(); };
            rows.Add(row);
        }
        // in einem Rutsch: einzeln ließe die Liste bei zehntausenden Funden stocken
        Found.AddRange(rows);
        SyncAllMarked();
        _nextFlush = DateTime.UtcNow.AddMilliseconds(Math.Min(Found.Count / 50, 10_000));
    }

    /// <summary>Seit der letzten Suche nichts gerettet; dauerte sie lange oder ist schon etwas markiert, ging mit den Funden Arbeit verloren.</summary>
    private bool _recovered, _longScan;

    /// <summary>Fragt nach, bevor ungerettete Funde verschwinden; <paramref name="action"/> beschriftet den Knopf.</summary>
    public bool MayDrop(string action) => App.Demo is not null || Found.Count == 0 || _recovered || !_longScan && MarkedCount == 0
        || Dialog.Ask(L.T($"{FoundText} Funde sind noch nicht gerettet und gehen dabei verloren.", $"{FoundText} found files have not been recovered yet and will be lost."), action, L.T("Zurück", "Back"));

    private void ClearResults()
    {
        _incoming.Clear();
        Found.Clear();
        _resultsDev?.Dispose();
        _resultsDev = null;
        _recovered = _longScan = false;
        Current = null;
        KindFilter = "All";
        AllMarked = false;
        Search = "";
    }

    /// <summary>Nur für Bildschirmfotos; null schreibt die gesammelten Funde in die Liste.</summary>
    public void Demo(FoundFile? f)
    {
        if (f is null) Flush();
        else Enqueue(f);
    }

    /// <summary>Kästchen im Tabellenkopf.</summary>
    [ObservableProperty] private bool _allMarked;

    private bool _syncing;

    partial void OnAllMarkedChanged(bool value)
    {
        if (!_syncing) MarkAll(value);
    }

    private void MarksChanged()
    {
        OnPropertyChanged(nameof(ShownText));
        SyncAllMarked();
    }

    /// <summary>Das Kästchen im Kopf zeigt, ob wirklich alle angezeigten markiert sind.</summary>
    private void SyncAllMarked()
    {
        _syncing = true;
        AllMarked = !FoundView.IsEmpty && FoundView.Cast<FoundRow>().All(r => r.Marked);
        _syncing = false;
    }

    private void MarkAll(bool on)
    {
        _bulkMark = true;
        try
        {
            foreach (var r in FoundView.Cast<FoundRow>()) r.Marked = on;
        }
        finally
        {
            _bulkMark = false;
        }
        OnPropertyChanged(nameof(ShownText));
    }

    private CancellationTokenSource? _previewCts;

    partial void OnCurrentChanged(FoundRow? value) => _ = LoadPreviewAsync(value);

    /// <summary>Bilder bis 40 MB als Vorschau, Text die ersten Zeilen; liest nur, schreibt nichts.</summary>
    private async Task LoadPreviewAsync(FoundRow? row)
    {
        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var ct = _previewCts.Token;
        Preview = null;
        PreviewText = "";
        if (row is null || App.Demo is not null && row.File.Kind != FileKind.Photo) return;
        try
        {
            var (img, text) = await Task.Run(() => Load(row.File), ct);
            if (ct.IsCancellationRequested) return;
            Preview = img;
            PreviewText = text ?? (img is null ? L.T("Keine Vorschau für diesen Dateityp.", "No preview for this file type.") : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException or OverflowException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or OperationCanceledException)
        {
            if (!ct.IsCancellationRequested) PreviewText = L.T("Vorschau nicht möglich: die Daten sind beschädigt oder überschrieben.", "No preview: the data is damaged or overwritten.");
        }
    }

    private static (BitmapSource? Image, string? Text) Load(FoundFile f)
    {
        if (f.Kind == FileKind.Photo && f.Size is > 0 and < 40_000_000 && f.Extension is "jpg" or "jpeg" or "png" or "gif" or "bmp" or "tif" or "tiff" or "ico" or "webp" or "heic")
        {
            using var s = f.Open();
            var ms = new MemoryStream();
            s.CopyTo(ms);
            ms.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = 640;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return (bmp, null);
        }
        if (f.Extension is "txt" or "csv" or "md" or "json" or "xml" or "html" or "htm" or "log" or "ini")
        {
            using var s = f.Open();
            var buf = new byte[4096];
            int n = s.Read(buf, 0, buf.Length);
            return (null, System.Text.Encoding.UTF8.GetString(buf, 0, n));
        }
        return (null, null);
    }

    /// <summary>Schreiben auf den Quelldatenträger überschriebe genau die Bereiche, aus denen gerettet wird; ist er nicht festzustellen, entscheidet der Benutzer.</summary>
    private async Task<bool> MayWriteTo(string path, int[] source)
    {
        if (source.Length == 0) return true;
        var same = await Task.Run(() => Drives.IsOn(path, source));
        if (same == true)
            Show(L.T("Bitte ein anderes Laufwerk wählen: auf denselben Datenträger zu schreiben kann die gesuchten Daten überschreiben.",
                     "Please choose another drive: writing to the same disk can overwrite the data you are looking for."), Tone.Error);
        return same is { } s ? !s : Dialog.Ask(L.T("Es lässt sich nicht feststellen, ob dieser Ordner auf dem durchsuchten Laufwerk liegt. Dann könnte das Schreiben die gesuchten Daten zerstören.",
                                                   "It cannot be determined whether this folder is on the searched drive. If it is, writing could destroy the data you are looking for."),
            L.T("Trotzdem verwenden", "Use anyway"), L.T("Abbrechen", "Cancel"));
    }

    [RelayCommand]
    private async Task Recover()
    {
        if (Waiting()) return;
        var list = Found.Where(f => f.Marked).Select(f => f.File).ToList();
        if (list.Count == 0) list = FoundView.Cast<FoundRow>().Select(f => f.File).ToList();
        if (list.Count == 0) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = L.T("Wohin retten? (ein anderes Laufwerk)", "Recover where? (another drive)"),
            InitialDirectory = Directory.Exists(Settings.LastTarget) ? Settings.LastTarget : "",
        };
        if (App.Demo is not null || dlg.ShowDialog() != true) return;
        var target = dlg.FolderName;
        if (!await MayWriteTo(target, ResultsDisks) || Waiting()) return;
        Settings.LastTarget = target;
        SaveSettings();
        var cts = new CancellationTokenSource();
        var dev = _resultsDev;
        if (dev is not null) dev.Cancel = cts.Token;
        var job = StartJob(L.T($"Rettet {Fmt.Count(list.Count)} Dateien", $"Recovering {Fmt.Count(list.Count)} files"), L.T("Retten", "Recovery"), SymbolRegular.ArrowDownload24, cts.Cancel);
        try
        {
            var result = await Task.Run(() => Recoverer.Save(list, target,
                new Progress<(int Done, int Total, string Name)>(p => job.Update((double)p.Done / Math.Max(1, p.Total), L.T($"{Fmt.Count(p.Done)} von {Fmt.Count(p.Total)}", $"{Fmt.Count(p.Done)} of {Fmt.Count(p.Total)}"), p.Name)), cts.Token));
            LastTargetFolder = target;
            _recovered |= result.Saved > 0 && result.Failed == 0;
            bool clean = result.Failed == 0 && result.Damaged == 0;
            Show(result.Failed == 0 && result.Damaged > 0
                    ? L.T($"{Fmt.Count(result.Saved)} gerettet, {Fmt.Count(result.Damaged)} davon beschädigt: {result.Errors.FirstOrDefault()}", $"{Fmt.Count(result.Saved)} recovered, {Fmt.Count(result.Damaged)} of them damaged: {result.Errors.FirstOrDefault()}")
                    : result.Failed == 0
                    ? L.T($"{Fmt.Count(result.Saved)} Dateien gerettet ({Fmt.Bytes(result.Bytes)}).", $"{Fmt.Count(result.Saved)} files recovered ({Fmt.Bytes(result.Bytes)}).")
                    : L.T($"{Fmt.Count(result.Saved)} gerettet, {Fmt.Count(result.Failed)} nicht{(result.Damaged > 0 ? $", {Fmt.Count(result.Damaged)} beschädigt" : "")}: {result.Errors.FirstOrDefault()}", $"{Fmt.Count(result.Saved)} recovered, {Fmt.Count(result.Failed)} failed{(result.Damaged > 0 ? $", {Fmt.Count(result.Damaged)} damaged" : "")}: {result.Errors.FirstOrDefault()}"),
                 clean ? Tone.Ok : Tone.Warn);
            Finish(job, L.T("Gerettet", "Recovered"), L.T($"{Fmt.Count(result.Saved)} Dateien ({Fmt.Bytes(result.Bytes)}) liegen im Zielordner", $"{Fmt.Count(result.Saved)} files ({Fmt.Bytes(result.Bytes)}) are in the target folder")
                    + (result.Failed == 0 ? "" : L.T($", {Fmt.Count(result.Failed)} gingen nicht", $", {Fmt.Count(result.Failed)} failed"))
                    + (result.Damaged == 0 ? "" : L.T($", {Fmt.Count(result.Damaged)} mit unlesbaren Stellen", $", {Fmt.Count(result.Damaged)} with unreadable parts")),
                clean ? Tone.Ok : Tone.Warn, L.T("Ordner öffnen", "Open folder"), OpenTarget, opensWindow: false);
        }
        catch (OperationCanceledException)
        {
            Show(L.T("Retten abgebrochen. Was schon fertig war, bleibt im Zielordner.", "Recovery cancelled. Finished files stay in the target folder."), Tone.Warn);
        }
        finally
        {
            if (dev is not null) dev.Cancel = default;
            job.End();
            cts.Dispose();
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTargetFolder))]
    private string _lastTargetFolder = "";

    public bool HasTargetFolder => LastTargetFolder.Length > 0;

    [RelayCommand]
    private void OpenTarget()
    {
        if (Directory.Exists(LastTargetFolder)) Shell.Open(LastTargetFolder);
    }
}

/// <summary>ObservableCollection, die viele Einträge mit einer einzigen Änderungsmeldung aufnimmt.</summary>
public sealed class BulkCollection<T> : ObservableCollection<T>
{
    public void AddRange(IEnumerable<T> items)
    {
        foreach (var i in items) Items.Add(i);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
    }
}
