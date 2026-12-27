using System.Buffers.Binary;
using System.Text;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Fs.Fat;

/// <summary>Gelöschte Dateien auf FAT12/16/32: Verzeichnisse durchgehen, Einträge mit 0xE5 melden.</summary>
public static class FatScanner
{
    private sealed class Geo
    {
        public FsType Type;
        public long ClusterSize;
        public long RootOffset;
        public int RootBytes;
        public uint RootCluster;
        public long DataOffset;
        public uint Clusters;
        public uint[] Fat = [];
        /// <summary>Beide Tabellen haben unlesbare Stellen: was frei ist, ist nicht sicher bekannt.</summary>
        public bool Damaged;

        public long Offset(uint c) => DataOffset + (c - 2L) * ClusterSize;
        public bool Valid(uint c) => c >= 2 && c < Clusters + 2L;
        public bool Used(uint c) => Fat[c] != 0;
    }

    private readonly record struct Entry(string Name, bool Dir, bool Deleted, uint Cluster, long Size, DateTime? Modified);

    public static void Scan(BlockDevice vol, ScanContext ctx)
    {
        var g = Read(vol) ?? throw new InvalidDataException(L.T("Kein FAT-Dateisystem.", "No FAT file system."));
        var queue = new Queue<(uint Cluster, string Path, bool Deleted)>();
        var seen = new HashSet<uint>();
        uint root = g.Type == FsType.Fat32 ? g.RootCluster : 0;
        seen.Add(root);
        queue.Enqueue((root, "", false));
        int done = 0;
        while (queue.Count > 0)
        {
            ctx.Token.ThrowIfCancellationRequested();
            var (cl, path, deleted) = queue.Dequeue();
            ctx.Report(done / (double)(done + queue.Count + 1), L.T("Durchsucht die Ordner", "Scanning folders"));
            done++;
            foreach (var raw in Parse(ReadDir(vol, g, cl, deleted)))
            {
                var e = raw;
                // Windows löscht auf FAT32 die obere Hälfte der Clusternummer mit
                bool sure = !(g.Type == FsType.Fat32 && e.Deleted && e.Cluster is > 0 and <= 0xFFFF && g.Clusters > 0xFFFF) || Locate(vol, g, ref e, ctx.Token);
                if (e.Dir)
                {
                    // gelöschter Ordner: nur, wenn sein Cluster noch frei ist, sonst liegt dort längst etwas anderes
                    if (g.Valid(e.Cluster) && (!e.Deleted || !g.Used(e.Cluster)) && seen.Add(e.Cluster))
                        queue.Enqueue((e.Cluster, FatCommon.Join(path, e.Name), deleted || e.Deleted));
                }
                else if ((e.Deleted || deleted) && e.Size <= vol.Length) ctx.Add(Make(vol, g, e, path, sure && !g.Damaged));
            }
        }
        ctx.Report(1, L.T("Durchsucht die Ordner", "Scanning folders"));
    }

    public static List<Extent>? FreeRanges(BlockDevice vol)
    {
        var g = Read(vol);
        return g is null || g.Damaged ? null : FatCommon.FreeRuns(g.Clusters, c => !g.Used(c), g.Offset, g.ClusterSize);
    }

    /// <summary>
    /// Sucht den Startcluster unter allen, die zur unteren Hälfte passen: Ordner nennen ihn selbst („.“), Dateien erkennt man an der Signatur.
    /// false = nicht eindeutig, dann bleibt es bei der Nummer im Eintrag.
    /// </summary>
    private static bool Locate(BlockDevice vol, Geo g, ref Entry e, CancellationToken ct)
    {
        if (e.Size == 0 && !e.Dir) return true;
        // shortcut: bis 128 Leseversuche je Datei (reicht bis 256 GB bei 32-KB-Clustern), darüber gilt sie als unsicher
        if (g.Clusters >> 16 > 128) return false;
        string ext = Path.GetExtension(e.Name).TrimStart('.').ToLowerInvariant();
        if (!e.Dir && FatCommon.Fits(ext, default) is null) return false;
        uint found = 0;
        bool reused = false;
        for (uint c = e.Cluster; g.Valid(c); c += 0x10000)
        {
            ct.ThrowIfCancellationRequested();
            if (g.Used(c))
            {
                reused = true;
                continue;
            }
            var d = vol.Read(g.Offset(c), 512);
            if (e.Dir ? !LooksLikeFirstCluster(d) || ClusterOf(d) != c : FatCommon.Fits(ext, d) != true) continue;
            if (found != 0) return false;
            found = c;
        }
        if (found == 0) return false;
        e = e with { Cluster = found };
        if (e.Dir || !reused) return true;
        // lag die Datei auf einem heute belegten Cluster, gehört der Fund zu einer anderen: dann passt auch das Ende nicht
        // shortcut: Musik bleibt unsicher, ihre Länge ergäbe sich erst aus dem Lesen der ganzen Datei
        if (ext is "jpg" or "jpeg") return vol.Read(g.Offset(found) + e.Size - 2, 2) is [0xFF, 0xD9];
        return ext is not ("mp3" or "flac" or "ogg" or "opus") && Carve.Carver.IsWhole(vol, g.Offset(found), e.Size, ct);
    }

    private static uint ClusterOf(ReadOnlySpan<byte> e) => BinaryPrimitives.ReadUInt16LittleEndian(e[26..]) | ((uint)BinaryPrimitives.ReadUInt16LittleEndian(e[20..]) << 16);

    private static FoundFile Make(BlockDevice vol, Geo g, Entry e, string folder, bool sure)
    {
        long needed = (e.Size + g.ClusterSize - 1) / g.ClusterSize;
        // die FAT-Kette ist nach dem Löschen genullt: zusammenhängend ab dem Startcluster annehmen
        var clusters = new List<uint>();
        if (g.Valid(e.Cluster))
            for (long c = e.Cluster; c < e.Cluster + needed && g.Valid((uint)c); c++) clusters.Add((uint)c);
        var extents = FatCommon.Extents(clusters, g.Offset, g.ClusterSize);
        return new FoundFile
        {
            Name = e.Name,
            Folder = folder,
            Size = e.Size,
            Modified = e.Modified,
            Origin = Origin.Deleted,
            Chance = FatCommon.ChanceOf(clusters, needed, g.Used, sure),
            Open = () => vol.Open(extents, e.Size),
        };
    }

    private static Geo? Read(BlockDevice vol)
    {
        var b = vol.Read(0, 512);
        var type = Partitions.Detect(b);
        if (type is not (FsType.Fat12 or FsType.Fat16 or FsType.Fat32)) return null;
        int bps = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(11)), spc = b[13];
        int reserved = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(14)), fats = b[16];
        int rootEntries = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(17));
        long total = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(19)) is var t16 and > 0 ? t16 : BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(32));
        long fatSize = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(22)) is var f16 and > 0 ? f16 : BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(36));
        long rootSectors = (rootEntries * 32L + bps - 1) / bps;
        var g = new Geo
        {
            Type = type,
            ClusterSize = (long)bps * spc,
            RootOffset = (reserved + fats * fatSize) * bps,
            RootBytes = rootEntries * 32,
            RootCluster = type == FsType.Fat32 ? BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(44)) : 0,
        };
        g.DataOffset = g.RootOffset + rootSectors * bps;
        int bits = type switch { FsType.Fat12 => 12, FsType.Fat16 => 16, _ => 32 };
        long fitInFat = fatSize * bps * 8 / bits - 2;
        g.Clusters = (uint)Math.Clamp(Math.Min((total - (g.DataOffset / bps)) / spc, fitInFat), 0, 0x0FFFFFF5);
        // shortcut: ganze FAT im Speicher (FAT32 mit 2 TB und 32-KB-Clustern: 256 MB); bei Bedarf stückweise lesen
        long entries = g.Clusters + 2L;
        byte[] raw = [];
        g.Damaged = true;
        for (int i = 0; i < Math.Max(1, fats) && g.Damaged; i++)
        {
            // unlesbare Stellen kämen als „frei“ an: dann die zweite Tabelle nehmen
            long bad = vol.BadBytes;
            raw = vol.Read((reserved + i * fatSize) * bps, (int)Math.Min(fatSize * bps, (entries * bits + 7) / 8));
            g.Damaged = vol.BadBytes != bad;
        }
        g.Fat = new uint[entries];
        for (long c = 0; c < entries; c++)
        {
            g.Fat[c] = bits switch
            {
                12 when c * 3 / 2 + 1 < raw.Length => (uint)((BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan((int)(c * 3 / 2))) >> (c % 2 == 1 ? 4 : 0)) & 0xFFF),
                16 when c * 2 + 1 < raw.Length => BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan((int)(c * 2))),
                32 when c * 4 + 3 < raw.Length => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan((int)(c * 4))) & 0x0FFFFFFF,
                _ => 0,
            };
        }
        return g;
    }

    /// <summary>Verzeichnisinhalt: Wurzel von FAT12/16 fest, sonst über die Kette; gelöschte Ordner zusammenhängend, solange es plausibel aussieht.</summary>
    private static byte[] ReadDir(BlockDevice vol, Geo g, uint start, bool deleted)
    {
        if (start == 0) return vol.Read(g.RootOffset, g.RootBytes);
        var ms = new MemoryStream();
        uint eoc = g.Type switch { FsType.Fat12 => 0xFF8, FsType.Fat16 => 0xFFF8, _ => 0x0FFFFFF8 };
        uint c = start;
        for (int i = 0; i < 4096 && g.Valid(c); i++)
        {
            var data = vol.Read(g.Offset(c), (int)g.ClusterSize);
            if (deleted)
            {
                if ((i == 0 ? !LooksLikeFirstCluster(data) : g.Used(c) || !Plausible(data))) break;
                ms.Write(data);
                if (HasEnd(data)) break;
                c++;
            }
            else
            {
                ms.Write(data);
                if (HasEnd(data) || g.Fat[c] >= eoc || g.Fat[c] < 2) break;
                c = g.Fat[c];
            }
        }
        return ms.ToArray();
    }

    private static bool LooksLikeFirstCluster(byte[] d) =>
        d.Length >= 64 && d[0] == '.' && d[1] == ' ' && (d[11] & 0x10) != 0 && d[32] == '.' && d[33] == '.' && (d[43] & 0x10) != 0 && Plausible(d);

    private static bool HasEnd(byte[] d)
    {
        for (int i = 0; i + 32 <= d.Length; i += 32)
            if (d[i] == 0) return true;
        return false;
    }

    /// <summary>Sieht jeder Eintrag bis zum Ende wie ein Verzeichniseintrag aus?</summary>
    private static bool Plausible(byte[] d)
    {
        for (int i = 0; i + 32 <= d.Length; i += 32)
        {
            if (d[i] == 0) return true;
            byte attr = d[i + 11];
            if (attr == 0x0F) continue;
            if ((attr & 0xC0) != 0) return false;
            for (int k = 1; k < 11; k++)
                if (d[i + k] < 0x20 || d[i + k] is (byte)'"' or (byte)'*' or (byte)'/' or (byte)':' or (byte)'<' or (byte)'>' or (byte)'?' or (byte)'\\' or (byte)'|') return false;
        }
        return true;
    }

    private static List<Entry> Parse(byte[] d)
    {
        var list = new List<Entry>();
        var lfn = new List<(byte Sum, string Part)>();
        for (int i = 0; i + 32 <= d.Length; i += 32)
        {
            var e = d.AsSpan(i, 32);
            if (e[0] == 0) break;
            byte attr = e[11];
            if (attr == 0x0F)
            {
                if (e[0] != 0xE5 && (e[0] & 0x40) != 0) lfn.Clear(); // neuer langer Name beginnt
                lfn.Add((e[13], LfnPart(e)));
                continue;
            }
            var parts = lfn.ToList();
            lfn.Clear();
            if ((attr & 0x08) != 0) continue; // Volumebezeichnung
            if (e[0] == '.' && (e[1] == ' ' || e[1] == '.')) continue;
            bool deleted = e[0] == 0xE5;
            byte first = e[0] == 0x05 ? (byte)0xE5 : e[0];
            string? longName = null;
            if (parts.Count > 0 && parts.All(p => p.Sum == parts[0].Sum))
            {
                // gelöscht: das erste Zeichen ist überschrieben, die Prüfsumme kennt es noch
                foreach (int cand in deleted ? Enumerable.Range(0, 256) : [first])
                {
                    if (Checksum((byte)cand, e) != parts[0].Sum) continue;
                    first = (byte)cand;
                    longName = string.Concat(Enumerable.Reverse(parts).Select(p => p.Part));
                    break;
                }
            }
            if (deleted && longName is null) first = (byte)'_';
            string name = longName is { Length: > 0 } ? longName : ShortName(first, e);
            list.Add(new Entry(name, (attr & 0x10) != 0, deleted, ClusterOf(e), BinaryPrimitives.ReadUInt32LittleEndian(e[28..]),
                FatCommon.DosTime(BinaryPrimitives.ReadUInt16LittleEndian(e[24..]), BinaryPrimitives.ReadUInt16LittleEndian(e[22..]))));
        }
        return list;
    }

    private static string LfnPart(ReadOnlySpan<byte> e)
    {
        var sb = new StringBuilder(13);
        foreach (var (off, n) in new[] { (1, 5), (14, 6), (28, 2) })
            for (int k = 0; k < n; k++)
            {
                char ch = (char)BinaryPrimitives.ReadUInt16LittleEndian(e[(off + k * 2)..]);
                if (ch is '\0' or '￿') return sb.ToString();
                sb.Append(ch);
            }
        return sb.ToString();
    }

    private static byte Checksum(byte first, ReadOnlySpan<byte> e)
    {
        byte sum = 0;
        for (int k = 0; k < 11; k++) sum = (byte)(((sum & 1) << 7) + (sum >> 1) + (k == 0 ? first : e[k]));
        return sum;
    }

    private static string ShortName(byte first, ReadOnlySpan<byte> e)
    {
        Span<byte> raw = stackalloc byte[11];
        e[..11].CopyTo(raw);
        raw[0] = first;
        var enc = Encoding.Latin1;
        string stem = enc.GetString(raw[..8]).TrimEnd(), ext = enc.GetString(raw[8..11]).TrimEnd();
        if ((e[12] & 0x08) != 0) stem = stem.ToLowerInvariant();
        if ((e[12] & 0x10) != 0) ext = ext.ToLowerInvariant();
        return ext.Length > 0 ? stem + "." + ext : stem;
    }
}
