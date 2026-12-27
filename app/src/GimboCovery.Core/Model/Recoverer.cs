using GimboCovery.Core.Disk;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Model;

/// <summary>Damaged: gespeichert, aber mit unlesbaren Stellen (Nullen).</summary>
public sealed record RecoverResult(int Saved, int Failed, long Bytes, List<string> Errors, int Damaged = 0);

/// <summary>Speichert Funde in einen Zielordner: je Herkunft ein Unterordner, darin die alten Ordner, nie etwas überschreiben.</summary>
public static class Recoverer
{
    public static RecoverResult Save(IReadOnlyList<FoundFile> files, string target, IProgress<(int Done, int Total, string Name)>? progress = null, CancellationToken ct = default)
    {
        int saved = 0, failed = 0, damaged = 0;
        long bytes = 0;
        var errors = new List<string>();
        var buf = new byte[1 << 20];
        string? real = null;
        for (int i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var f = files[i];
            progress?.Report((i, files.Count, f.Name));
            string part = "";
            try
            {
                var path = TargetPath(target, f);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                path = Unique(path);
                // erst unter .part schreiben: bei Abbruch oder Absturz sieht nichts Halbes wie gerettet aus
                var tmp = Unique(path + ".part");
                long written = 0, bad;
                using (var src = f.Open())
                using (var dst = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    part = tmp;
                    // eine Verknüpfung im Zielordner darf nicht hinausführen: die App schreibt mit Adminrechten
                    real ??= RealFolder(target);
                    if (Native.FinalPath(dst.SafeFileHandle) is { } at && !at.StartsWith(real, StringComparison.OrdinalIgnoreCase))
                        throw new IOException(L.T("Der Unterordner führt aus dem Zielordner hinaus.", "The subfolder leads out of the target folder."));
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        dst.Write(buf, 0, n);
                        written += n;
                    }
                    bad = (src as ExtentStream)?.BadBytes ?? 0;
                }
                // zu kurz (Handy abgesteckt, Datei inzwischen weg): nicht als gerettet zählen
                if (f.Size > 0 && written != f.Size)
                    throw new IOException(L.T($"Unvollständig ({Fmt.Bytes(written)} von {Fmt.Bytes(f.Size)}).", $"Incomplete ({Fmt.Bytes(written)} of {Fmt.Bytes(f.Size)})."));
                if (f.Modified is { } m && m.Year > 1980 && m < DateTime.Now.AddDays(2)) File.SetLastWriteTime(part, m);
                File.Move(part, path);
                part = "";
                bytes += written;
                saved++;
                if (bad == 0) continue;
                damaged++;
                if (errors.Count < 50) errors.Add($"{f.FullPath}: " + L.T($"{Fmt.Bytes(bad)} unlesbar", $"{Fmt.Bytes(bad)} unreadable"));
            }
            catch (OperationCanceledException)
            {
                TryDelete(part);
                throw;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
            {
                TryDelete(part);
                failed++;
                if (errors.Count < 50) errors.Add($"{f.FullPath}: {ex.Message}");
            }
        }
        progress?.Report((files.Count, files.Count, ""));
        return new RecoverResult(saved, failed, bytes, errors, damaged);
    }

    private static string RealFolder(string target)
    {
        Directory.CreateDirectory(target);
        using var h = Native.OpenPath(target);
        return h.IsInvalid || Native.FinalPath(h) is not { } p ? "" : p.TrimEnd('\\') + "\\";
    }

    /// <summary>Namen kommen von einem fremden Datenträger: bereinigen (kein „..“, keine verbotenen Zeichen).</summary>
    public static string TargetPath(string target, FoundFile f)
    {
        var parts = new List<string> { OriginFolder(f) };
        if (f.Origin == Origin.DeepScan) parts.Add(KindFolder(f.Kind));
        parts.AddRange(f.Folder.Split('\\', '/').Select(Clean).Where(p => p.Length > 0));
        string name = Clean(f.Name);
        parts.Add(name.Length > 0 ? name : "datei");
        var root = Path.GetFullPath(target);
        var full = Path.GetFullPath(Path.Combine([root, .. parts]));
        if (!full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T("Ungültiger Dateiname: ", "Invalid file name: ") + f.FullPath);
        return full;
    }

    internal static string Clean(string segment)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = new string(segment.Select(c => bad.Contains(c) || c < 32 ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if (s is "." or ".." || s.Trim('.').Length == 0) return "";
        // Windows-Gerätenamen (CON, NUL, COM1 …) als Dateiname gehen nicht
        var stem = Path.GetFileNameWithoutExtension(s).ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" || (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]))) s = "_" + s;
        if (s.Length <= 200) return s;
        var ext = Path.GetExtension(s) is { Length: <= 20 } e ? e : "";
        return s[..(200 - ext.Length)].TrimEnd(' ', '.') + ext;
    }

    private static string Unique(string path)
    {
        if (!Path.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path)!, stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            var p = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!Path.Exists(p)) return p;
        }
    }

    private static void TryDelete(string path)
    {
        if (path.Length == 0) return;
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static string OriginFolder(FoundFile f) => f.Origin switch
    {
        Origin.Deleted => L.T("Gelöscht", "Deleted"),
        Origin.DeepScan => L.T("Tiefensuche", "Deep scan"),
        Origin.RecycleBin => L.T("Papierkorb", "Recycle bin"),
        Origin.ShadowCopy => L.T("Schattenkopie", "Shadow copy"),
        _ => L.T("Handy", "Phone"),
    };

    public static string KindFolder(FileKind k) => k switch
    {
        FileKind.Photo => L.T("Fotos", "Photos"),
        FileKind.Video => L.T("Videos", "Videos"),
        FileKind.Music => L.T("Musik", "Music"),
        FileKind.Document => L.T("Dokumente", "Documents"),
        FileKind.Archive => L.T("Archive", "Archives"),
        _ => L.T("Andere", "Other"),
    };
}
