using CommunityToolkit.Mvvm.ComponentModel;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

public enum SourceKind
{
    Disk,
    Volume,
    Image,
}

/// <summary>Datenträger, Volume, Abbilddatei oder Partition darin.</summary>
public sealed partial class SourceRow : ObservableObject
{
    public required SourceKind Kind { get; init; }
    public required string Title { get; init; }
    public string Detail { get; init; } = "";
    public required Func<BlockDevice> Open { get; init; }
    /// <summary>Nur mit Laufwerksbuchstaben; dann gibt es auch Papierkorb und Schattenkopien.</summary>
    public string? Root { get; init; }
    /// <summary>Datenträger, auf denen die Quelle liegt; leer bei Abbildern.</summary>
    public int[] Disks { get; init; } = [];
    /// <summary>Abbilddatei; diese Zeilen bleiben beim Aktualisieren stehen.</summary>
    public string? ImageFile { get; init; }
    /// <summary>Enthält Partitionen oder ist ein ganzer Datenträger: ohne eigenes Dateisystem.</summary>
    public bool IsWhole { get; init; }
    public long Offset { get; init; }
    public FsType Fs { get; init; }
    public long Size { get; init; }
    /// <summary>SSD mit TRIM: gelöschte Bereiche sind meist schon geleert.</summary>
    public bool TrimWarning { get; init; }
    /// <summary>Dieselbe Quelle nach dem Aktualisieren; der Name allein kommt oft doppelt vor.</summary>
    public bool IsSame(SourceRow o) => (Kind, Root, Offset, Size, Title) == (o.Kind, o.Root, o.Offset, o.Size, o.Title) && Disks.SequenceEqual(o.Disks);
    public bool Indent => Kind == SourceKind.Volume;

    public SymbolRegular Icon => Kind switch
    {
        SourceKind.Disk => SymbolRegular.HardDrive20,
        SourceKind.Image => SymbolRegular.DocumentData20,
        _ => SymbolRegular.Storage20,
    };

    public string SizeText => Fmt.Bytes(Size);
    private string FsText => Kind == SourceKind.Disk ? "" : Fs == FsType.Unknown ? L.T("Dateisystem unbekannt", "Unknown file system") : Partitions.Text(Fs);
    public string InfoText => string.Join(" · ", new[] { FsText, Detail }.Where(s => s.Length > 0));
    public string FullText => string.Join(" · ", new[] { InfoText, SizeText }.Where(s => s.Length > 0));
}

public sealed partial class FoundRow(FoundFile file) : ObservableObject
{
    public FoundFile File { get; } = file;

    [ObservableProperty] private bool _marked;

    public string Name => File.Name;
    public string Folder => File.Folder;
    public long Size => File.Size;
    public string SizeText => Fmt.Bytes(File.Size);
    public string DateText => (File.Deleted ?? File.Modified) is { } d ? d.ToString("g", L.Culture) : "";
    public string Note => File.Note;

    public string OriginText => File.Origin switch
    {
        Origin.Deleted => L.T("Gelöscht", "Deleted"),
        Origin.DeepScan => L.T("Tiefensuche", "Deep scan"),
        Origin.RecycleBin => L.T("Papierkorb", "Recycle bin"),
        Origin.ShadowCopy => L.T("Schattenkopie", "Shadow copy"),
        _ => L.T("Handy", "Phone"),
    };

    public string ChanceText => File.Chance switch
    {
        Chance.Good => L.T("Gut", "Good"),
        Chance.Partial => L.T("Teils überschrieben", "Partly overwritten"),
        Chance.Poor => L.T("Überschrieben", "Overwritten"),
        _ => L.T("Unbekannt", "Unknown"),
    };

    /// <summary>Farbe als Name einer Ressource, damit sie dem Design folgt.</summary>
    public string ChanceTint => File.Chance switch
    {
        Chance.Good => "OkBrush",
        Chance.Partial => "WarnBrush",
        Chance.Poor => "ErrBrush",
        _ => "Text3",
    };

    public SymbolRegular KindIcon => File.Kind switch
    {
        FileKind.Photo => SymbolRegular.Image20,
        FileKind.Video => SymbolRegular.Video20,
        FileKind.Music => SymbolRegular.MusicNote220,
        FileKind.Document => SymbolRegular.DocumentText20,
        FileKind.Archive => SymbolRegular.FolderZip20,
        _ => SymbolRegular.Document20,
    };

    public bool Matches(string search) => search.Length == 0
        || Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Folder.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>Anzahl, Größe und gute Chancen einer Dateiart.</summary>
public sealed partial class KindStat(string key, string name, string? tint) : ObservableObject
{
    private int _count, _good;
    private long _size;

    /// <summary>„All“ oder ein <see cref="FileKind"/>-Name.</summary>
    public string Key { get; } = key;
    public FileKind? Kind { get; } = Enum.TryParse<FileKind>(key, out var k) ? k : null;
    public string Name { get; } = name;
    public string? Tint { get; } = tint;

    [ObservableProperty] private bool _selected;

    public int Good => _good;
    public int Count => _count;
    public double Share => _count == 0 ? 0 : (double)_good / _count;
    public string CountText => Fmt.Count(_count);
    public string SizeText => _count == 0 ? "–" : Fmt.Bytes(_size);
    public string ShareText => _count == 0 ? L.T("Noch keine Funde", "Nothing found yet") : L.T($"{Share * 100:0} % mit guten Chancen", $"{Share * 100:0} % with good chances");

    public void Reset() => (_count, _good, _size) = (0, 0, 0);

    public void Add(FoundFile f)
    {
        _count++;
        _size += f.Size;
        if (f.Chance == Chance.Good) _good++;
    }

    /// <summary>Alle Werte auf einmal melden.</summary>
    public void Publish() => OnPropertyChanged("");
}
