using System.Buffers.Binary;
using System.Text;
using GimboCovery.Core.Model;

namespace GimboCovery.Core.Windows;

/// <summary>Papierkorb eines Laufwerks: je gelöschtem Eintrag eine $I-Datei (Größe, Zeit, Originalpfad) und daneben der Inhalt als $R.</summary>
public static class RecycleBin
{
    public sealed record Info(long Size, DateTime Deleted, string OriginalPath);

    public static void Scan(string root, ScanContext ctx) => ScanFolder(Path.Combine(root, "$Recycle.Bin"), ctx);

    internal static void ScanFolder(string bin, ScanContext ctx)
    {
        if (!Directory.Exists(bin)) return;
        string[] sids;
        try { sids = Directory.GetDirectories(bin); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        for (int s = 0; s < sids.Length; s++)
        {
            ctx.Token.ThrowIfCancellationRequested();
            ctx.Report((double)s / sids.Length, Util.L.T("Liest den Papierkorb", "Reading the recycle bin"));
            string[] infos;
            // Papierkorb anderer Benutzer: ohne Rechte still übergehen
            try { infos = Directory.GetFiles(sids[s], "$I*"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (var i in infos)
            {
                ctx.Token.ThrowIfCancellationRequested();
                try { Entry(sids[s], i, ctx); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // nur dieser Eintrag fehlt
            }
        }
    }

    private static void Entry(string sid, string i, ScanContext ctx)
    {
        if (Parse(File.ReadAllBytes(i)) is not { } info) return;
        var r = Path.Combine(sid, "$R" + Path.GetFileName(i)[2..]);
        var orig = info.OriginalPath;
        var rel = orig[(Path.GetPathRoot(orig)?.Length ?? 0)..].TrimStart('\\');
        if (File.Exists(r)) Add(ctx, r, Path.GetDirectoryName(rel) ?? "", Path.GetFileName(rel), info.Deleted);
        else if (Directory.Exists(r))
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in Directory.EnumerateFiles(r, "*", opts))
            {
                ctx.Token.ThrowIfCancellationRequested();
                var sub = Path.GetDirectoryName(Path.GetRelativePath(r, f)) ?? "";
                Add(ctx, f, Path.Join(rel, sub).TrimEnd('\\'), Path.GetFileName(f), info.Deleted);
            }
        }
    }

    private static void Add(ScanContext ctx, string file, string folder, string name, DateTime deleted)
    {
        var fi = new FileInfo(file);
        if (!fi.Exists) return; // inzwischen geleert
        ctx.Add(new FoundFile
        {
            Name = name,
            Folder = folder,
            Size = fi.Length,
            Modified = fi.LastWriteTime,
            Deleted = deleted,
            Origin = Origin.RecycleBin,
            Chance = Chance.Good,
            Open = () => File.OpenRead(file),
        });
    }

    /// <summary>$I-Datei: Version 1 (Vista bis 8.1, Pfad fest 260 Zeichen) oder 2 (ab Windows 10, Pfad mit Länge). null bei Unbekanntem.</summary>
    public static Info? Parse(ReadOnlySpan<byte> b)
    {
        if (b.Length < 24) return null;
        long version = BinaryPrimitives.ReadInt64LittleEndian(b);
        long size = BinaryPrimitives.ReadInt64LittleEndian(b[8..]);
        long time = BinaryPrimitives.ReadInt64LittleEndian(b[16..]);
        ReadOnlySpan<byte> name;
        if (version == 1) name = b[24..Math.Min(b.Length, 24 + 520)];
        else if (version == 2 && b.Length >= 28)
        {
            int chars = BinaryPrimitives.ReadInt32LittleEndian(b[24..]);
            if (chars <= 0 || 28 + chars * 2L > b.Length) return null;
            name = b.Slice(28, chars * 2);
        }
        else return null;
        var path = Encoding.Unicode.GetString(name);
        int z = path.IndexOf('\0');
        if (z >= 0) path = path[..z];
        if (path.Length == 0) return null;
        DateTime deleted;
        try { deleted = DateTime.FromFileTime(time); }
        catch (ArgumentOutOfRangeException) { deleted = default; }
        return new Info(size, deleted, path);
    }
}
