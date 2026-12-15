using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

    /// <summary>„All“, „Photo“, „Video“ … (Filter-Chips).</summary>
    [ObservableProperty] private string _kindFilter = "All";
    [ObservableProperty] private string _search = "";
    /// <summary>Nur Funde mit guter Chance zeigen.</summary>
    [ObservableProperty] private bool _onlyGood;
    [ObservableProperty] private FoundRow? _current;
    [ObservableProperty] private BitmapSource? _preview;
    [ObservableProperty] private string _previewText = "";

    public int CountAll => Found.Count;
    public int CountPhoto => _kinds[(int)FileKind.Photo];
    public int CountVideo => _kinds[(int)FileKind.Video];
    public int CountMusic => _kinds[(int)FileKind.Music];
    public int CountDocument => _kinds[(int)FileKind.Document];
    public int CountArchive => _kinds[(int)FileKind.Archive];
    public int CountOther => _kinds[(int)FileKind.Other];

    /// <summary>Funde je Art, einmal je Änderung gezählt (nicht sechsmal durch die ganze Liste).</summary>
    private readonly int[] _kinds = new int[Enum.GetValues<FileKind>().Length];

    /// <summary>Während „Alle markieren“: nicht nach jeder Zeile die Summe neu rechnen.</summary>
    private bool _bulkMark;

    public bool HasFound => Found.Count > 0;
    public int MarkedCount => Found.Count(f => f.Marked);
    public string MarkedText => MarkedCount is var n and > 0
        ? L.T($"{n:N0} markiert · {Fmt.Bytes(Found.Where(f => f.Marked).Sum(f => f.Size))}", $"{n:N0} marked · {Fmt.Bytes(Found.Where(f => f.Marked).Sum(f => f.Size))}")
        : L.T("Nichts markiert: Retten nimmt alle angezeigten.", "Nothing marked: recover takes all shown.");

    public int ShownCount => FoundView.Cast<object>().Count();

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

    partial void OnKindFilterChanged(string value) => RefreshView();
    partial void OnSearchChanged(string value) => RefreshView();
    partial void OnOnlyGoodChanged(bool value) => RefreshView();

    private void RefreshView()
    {
        FoundView.Refresh();
        OnPropertyChanged(nameof(ShownCount));
    }

    private void Counts()
    {
        Array.Clear(_kinds);
        foreach (var r in Found) _kinds[(int)r.File.Kind]++;
        foreach (var p in new[] { nameof(CountAll), nameof(CountPhoto), nameof(CountVideo), nameof(CountMusic), nameof(CountDocument), nameof(CountArchive), nameof(CountOther), nameof(HasFound), nameof(ShownCount), nameof(MarkedText) })
            OnPropertyChanged(p);
    }

    private void Enqueue(FoundFile f) => _incoming.Enqueue(f);

    /// <summary>Gesammelte Funde in die Liste (im UI-Thread, gebündelt).</summary>
    private void Flush()
    {
        if (_incoming.IsEmpty) return;
        var rows = new List<FoundRow>();
        while (_incoming.TryDequeue(out var f))
        {
            var row = new FoundRow(f);
            row.PropertyChanged += (_, e) => { if (!_bulkMark && e.PropertyName == nameof(FoundRow.Marked)) OnPropertyChanged(nameof(MarkedText)); };
            rows.Add(row);
        }
        // in einem Rutsch: einzeln hinzufügen ließe die Liste bei zehntausenden Funden stocken (zählt über CollectionChanged)
        Found.AddRange(rows);
    }

    private void ClearResults()
    {
        _incoming.Clear();
        Found.Clear();
        _resultsDev?.Dispose();
        _resultsDev = null;
        Current = null;
        KindFilter = "All";
        Search = "";
    }

    /// <summary>Nur für Bildschirmfotos: Fund aufnehmen; null schreibt die gesammelten in die Liste.</summary>
    public void Demo(FoundFile? f)
    {
        if (f is null) Flush();
        else Enqueue(f);
    }

    public void MarkAll(bool on)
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
        OnPropertyChanged(nameof(MarkedText));
    }

    // ---------- Vorschau ----------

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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException or OperationCanceledException)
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

    // ---------- Retten ----------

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
        // Retten auf denselben Datenträger überschreibt genau die Bereiche, aus denen gerade gerettet wird
        if (ResultsDisk >= 0 && Drives.DiskOf(target) == ResultsDisk)
        {
            Show(L.T("Bitte ein anderes Laufwerk wählen: Retten auf denselben Datenträger kann die gesuchten Daten überschreiben.",
                     "Please choose another drive: recovering to the same disk can overwrite the data you are looking for."), InfoBarSeverity.Error);
            return;
        }
        Settings.LastTarget = target;
        SaveSettings();
        var cts = new CancellationTokenSource();
        var job = StartJob(L.T($"Rettet {list.Count:N0} Dateien", $"Recovering {list.Count:N0} files"), SymbolRegular.ArrowDownload24, cts.Cancel);
        try
        {
            var result = await Task.Run(() => Recoverer.Save(list, target,
                new Progress<(int Done, int Total, string Name)>(p => job.Update((double)p.Done / Math.Max(1, p.Total), L.T($"{p.Done:N0} von {p.Total:N0}", $"{p.Done:N0} of {p.Total:N0}"), p.Name)), cts.Token));
            LastTargetFolder = target;
            Show(result.Failed == 0
                    ? L.T($"{result.Saved:N0} Dateien gerettet ({Fmt.Bytes(result.Bytes)}).", $"{result.Saved:N0} files recovered ({Fmt.Bytes(result.Bytes)}).")
                    : L.T($"{result.Saved:N0} gerettet, {result.Failed:N0} nicht: {result.Errors.FirstOrDefault()}", $"{result.Saved:N0} recovered, {result.Failed:N0} failed: {result.Errors.FirstOrDefault()}"),
                 result.Failed == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        }
        catch (OperationCanceledException)
        {
            Show(L.T("Retten abgebrochen. Was schon fertig war, bleibt im Zielordner.", "Recovery cancelled. Finished files stay in the target folder."), InfoBarSeverity.Warning);
        }
        finally
        {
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
        if (Directory.Exists(LastTargetFolder)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{LastTargetFolder}\"") { UseShellExecute = true });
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
