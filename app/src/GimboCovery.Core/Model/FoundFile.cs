namespace GimboCovery.Core.Model;

public enum Origin
{
    /// <summary>Im Dateisystem noch verzeichnet, mit Namen und Ordner.</summary>
    Deleted,
    /// <summary>An der Signatur erkannt, ohne Originalnamen.</summary>
    DeepScan,
    RecycleBin,
    /// <summary>Ältere Fassung oder gelöschte Datei.</summary>
    ShadowCopy,
    Phone,
}

public enum Chance
{
    Unknown,
    /// <summary>Bereiche frei, Prüfung bestanden.</summary>
    Good,
    /// <summary>Teile schon überschrieben.</summary>
    Partial,
    /// <summary>Weitgehend überschrieben oder leer.</summary>
    Poor,
}

public sealed class FoundFile
{
    public required string Name { get; init; }
    /// <summary>Ordner relativ zum Laufwerk, mit „\“ getrennt, ohne führenden Strich; leer = unbekannt oder Wurzel.</summary>
    public string Folder { get; init; } = "";
    public long Size { get; init; }
    public DateTime? Modified { get; init; }
    /// <summary>Löschzeitpunkt, wenn bekannt (Papierkorb).</summary>
    public DateTime? Deleted { get; init; }
    public Origin Origin { get; init; }
    public Chance Chance { get; set; }
    /// <summary>Kurzer Zusatz, z. B. „Vorschaubild“ oder „Stand vom 3. Dezember“.</summary>
    public string Note { get; init; } = "";
    /// <summary>Nur lesend; jeder Aufruf liefert einen neuen Stream.</summary>
    public required Func<Stream> Open { get; init; }

    public string Extension => Path.GetExtension(Name).TrimStart('.').ToLowerInvariant();
    private FileKind? _kind;
    /// <summary>Gemerkt, weil Zähler und Filter bei jedem Durchlauf fragen.</summary>
    public FileKind Kind => _kind ??= FileTypes.KindOf(Extension);
    public string FullPath => Folder.Length == 0 ? Name : Folder + "\\" + Name;
}
