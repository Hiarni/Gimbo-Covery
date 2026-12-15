namespace GimboCovery.Core.Model;

/// <summary>Woher ein Fund stammt.</summary>
public enum Origin
{
    /// <summary>Gelöscht, aber im Dateisystem noch verzeichnet (mit Namen und Ordner).</summary>
    Deleted,
    /// <summary>Tiefensuche: an der Dateisignatur erkannt, ohne Originalnamen.</summary>
    DeepScan,
    /// <summary>Im Papierkorb von Windows.</summary>
    RecycleBin,
    /// <summary>Ältere Fassung oder gelöschte Datei aus einer Schattenkopie (Wiederherstellungspunkt, Dateiversion).</summary>
    ShadowCopy,
    /// <summary>Vom Android-Handy über ADB.</summary>
    Phone,
}

/// <summary>Wie gut die Rettung aussieht.</summary>
public enum Chance
{
    Unknown,
    /// <summary>Alle Daten noch da (Bereiche frei, Prüfung bestanden).</summary>
    Good,
    /// <summary>Teile schon überschrieben.</summary>
    Partial,
    /// <summary>Weitgehend überschrieben oder leer.</summary>
    Poor,
}

/// <summary>Ein gefundenes Stück, das sich retten lässt.</summary>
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
    /// <summary>Öffnet den Inhalt nur lesend (für Vorschau und Retten); jeder Aufruf liefert einen neuen Stream.</summary>
    public required Func<Stream> Open { get; init; }

    public string Extension => Path.GetExtension(Name).TrimStart('.').ToLowerInvariant();
    private FileKind? _kind;
    /// <summary>Einmal bestimmt und gemerkt (Zähler und Filter fragen bei jedem Durchlauf).</summary>
    public FileKind Kind => _kind ??= FileTypes.KindOf(Extension);
    public string FullPath => Folder.Length == 0 ? Name : Folder + "\\" + Name;
}
