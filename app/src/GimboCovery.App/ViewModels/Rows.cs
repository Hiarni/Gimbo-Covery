using System.Windows.Media;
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

/// <summary>Ein Eintrag in der Laufwerksliste: ganzer Datenträger, ein Volume darauf oder eine Abbilddatei bzw. eine Partition darin.</summary>
public sealed partial class SourceRow : ObservableObject
{
    public required SourceKind Kind { get; init; }
    public required string Title { get; init; }
    public string Detail { get; init; } = "";
    public required Func<BlockDevice> Open { get; init; }
    /// <summary>„E:\“, wenn das Volume einen Buchstaben hat (dann auch Papierkorb und Schattenkopien).</summary>
    public string? Root { get; init; }
    /// <summary>Datenträgernummer (-1 bei Abbildern): Retten auf denselben Datenträger wird verhindert.</summary>
    public int DiskNumber { get; init; } = -1;
    public FsType Fs { get; init; }
    public long Size { get; init; }
    /// <summary>SSD mit TRIM: gelöschte Daten sind dort meist schon geleert.</summary>
    public bool TrimWarning { get; init; }
    public bool Indent => Kind == SourceKind.Volume;

    public SymbolRegular Icon => Kind switch
    {
        SourceKind.Disk => SymbolRegular.HardDrive20,
        SourceKind.Image => SymbolRegular.DocumentData20,
        _ => SymbolRegular.Storage20,
    };

    public string SizeText => Fmt.Bytes(Size);
    public string FsText => Kind == SourceKind.Disk ? "" : Fs == FsType.Unknown ? L.T("Dateisystem unbekannt", "Unknown file system") : Partitions.Text(Fs);
}

/// <summary>Ein Fund in der Ergebnisliste.</summary>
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

    /// <summary>Farbe des Punkts vor dem Zustand: grün, gelb, rot, grau.</summary>
    public Brush ChanceBrush => File.Chance switch
    {
        Chance.Good => Tone(0x2E, 0xA0, 0x43),
        Chance.Partial => Tone(0xD8, 0x9B, 0x1A),
        Chance.Poor => Tone(0xD1, 0x34, 0x38),
        _ => Tone(0x8A, 0x8A, 0x8A),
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

    private static SolidColorBrush Tone(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public bool Matches(string search) => search.Length == 0
        || Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || Folder.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}
