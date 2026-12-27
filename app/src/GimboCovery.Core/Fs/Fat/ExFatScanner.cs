using System.Buffers.Binary;
using System.Text;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Fs.Fat;

/// <summary>Gelöschte Dateien auf exFAT: Eintragssätze mit gelöschtem In-Use-Bit (0x05, 0x40, 0x41).</summary>
public static class ExFatScanner
{
    private sealed class Geo
    {
        public long ClusterSize;
        public long HeapOffset;
        public uint Clusters;
        public uint Root;
        public uint[] Fat = [];
        /// <summary>Leer, wenn unlesbar oder nicht gefunden: dann ist nicht bekannt, was frei ist.</summary>
        public byte[] Bitmap = [];

        public long Offset(uint c) => HeapOffset + (c - 2L) * ClusterSize;
        public bool Valid(uint c) => c >= 2 && c < Clusters + 2L;
        public bool Used(uint c) => Valid(c) && (c - 2) / 8 < Bitmap.Length && (Bitmap[(c - 2) / 8] & (1 << (int)((c - 2) % 8))) != 0;
    }

    private readonly record struct Entry(string Name, bool Dir, bool Deleted, uint Cluster, long Size, bool NoChain, DateTime? Modified);

    public static void Scan(BlockDevice vol, ScanContext ctx)
    {
        var g = Read(vol) ?? throw new InvalidDataException(L.T("Kein exFAT-Dateisystem.", "No exFAT file system."));
        var queue = new Queue<(Entry Dir, string Path, bool Deleted)>();
        var seen = new HashSet<uint> { g.Root };
        queue.Enqueue((new Entry("", true, false, g.Root, 0, false, null), "", false));
        int done = 0;
        while (queue.Count > 0)
        {
            ctx.Token.ThrowIfCancellationRequested();
            var (dir, path, deleted) = queue.Dequeue();
            ctx.Report(done / (double)(done + queue.Count + 1), L.T("Durchsucht die Ordner", "Scanning folders"));
            done++;
            var data = dir.Cluster == g.Root && path.Length == 0 ? ReadChain(vol, g, g.Root) : ReadAll(vol, g, Layout(g, dir, out _));
            // gelöschter Ordner: sein erster Eintrag muss ein Dateisatz sein, sonst liegt dort etwas anderes
            if (deleted && (data.Length == 0 || (data[0] & 0x7F) != 0x05)) continue;
            foreach (var e in Parse(data))
            {
                if (e.Dir)
                {
                    if (g.Valid(e.Cluster) && e.Size is > 0 and <= 256L << 20 && (!e.Deleted || !g.Used(e.Cluster)) && seen.Add(e.Cluster))
                        queue.Enqueue((e, FatCommon.Join(path, e.Name), deleted || e.Deleted));
                }
                else if ((e.Deleted || deleted) && e.Size <= vol.Length) ctx.Add(Make(vol, g, e, path));
            }
        }
        ctx.Report(1, L.T("Durchsucht die Ordner", "Scanning folders"));
    }

    public static List<Extent>? FreeRanges(BlockDevice vol)
    {
        var g = Read(vol);
        return g is null || g.Bitmap.Length == 0 ? null : FatCommon.FreeRuns(g.Clusters, c => !g.Used(c), g.Offset, g.ClusterSize);
    }

    private static FoundFile Make(BlockDevice vol, Geo g, Entry e, string folder)
    {
        var clusters = Layout(g, e, out bool guessed);
        var extents = FatCommon.Extents(clusters, g.Offset, g.ClusterSize);
        return new FoundFile
        {
            Name = e.Name,
            Folder = folder,
            Size = e.Size,
            Modified = e.Modified,
            Origin = Origin.Deleted,
            Chance = FatCommon.ChanceOf(clusters, (e.Size + g.ClusterSize - 1) / g.ClusterSize, g.Used, sure: !guessed && g.Bitmap.Length > 0),
            Open = () => vol.Open(extents, e.Size),
        };
    }

    /// <summary>Cluster einer Datei: ohne FAT-Kette zusammenhängend; mit Kette diese, wenn sie genau passt, sonst ebenfalls zusammenhängend.</summary>
    private static List<uint> Layout(Geo g, Entry e, out bool guessed)
    {
        guessed = false;
        long needed = (e.Size + g.ClusterSize - 1) / g.ClusterSize;
        var list = new List<uint>();
        if (!g.Valid(e.Cluster) || needed == 0) return list;
        if (!e.NoChain)
        {
            uint c = e.Cluster;
            while (g.Valid(c) && list.Count < needed)
            {
                list.Add(c);
                c = g.Fat[c];
            }
            if (list.Count == needed && !g.Valid(c)) return list;
            list.Clear();
            guessed = true;
        }
        for (long c = e.Cluster; c < e.Cluster + needed && g.Valid((uint)c); c++) list.Add((uint)c);
        return list;
    }

    private static byte[] ReadAll(BlockDevice vol, Geo g, List<uint> clusters)
    {
        var ms = new MemoryStream();
        foreach (var c in clusters) ms.Write(vol.Read(g.Offset(c), (int)g.ClusterSize));
        return ms.ToArray();
    }

    private static byte[] ReadChain(BlockDevice vol, Geo g, uint start)
    {
        var list = new List<uint>();
        for (uint c = start; g.Valid(c) && list.Count < 8192 && !list.Contains(c); c = g.Fat[c]) list.Add(c);
        return ReadAll(vol, g, list);
    }

    private static Geo? Read(BlockDevice vol)
    {
        var b = vol.Read(0, 512);
        if (Partitions.Detect(b) != FsType.ExFat) return null;
        int bpsShift = b[108], spcShift = b[109];
        if (bpsShift is < 9 or > 12 || bpsShift + spcShift > 25) return null;
        long bps = 1L << bpsShift;
        var g = new Geo
        {
            ClusterSize = bps << spcShift,
            HeapOffset = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(88)) * bps,
            Clusters = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(92)),
            Root = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(96)),
        };
        long fatOffset = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(80)) * bps;
        long fatBytes = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(84)) * bps;
        g.Clusters = (uint)Math.Min(g.Clusters, Math.Max(0, fatBytes / 4 - 2));
        // shortcut: ganze FAT im Speicher (4 Byte je Cluster); bei sehr großen Laufwerken stückweise lesen
        var raw = vol.Read(fatOffset, (int)Math.Min(fatBytes, (g.Clusters + 2L) * 4));
        g.Fat = new uint[g.Clusters + 2L];
        for (int c = 0; c * 4 + 3 < raw.Length && c < g.Fat.Length; c++) g.Fat[c] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(c * 4));
        // Belegungstabelle steht als Eintrag 0x81 in der Wurzel
        var root = ReadChain(vol, g, g.Root);
        for (int i = 0; i + 32 <= root.Length && root[i] != 0; i += 32)
        {
            if (root[i] != 0x81) continue;
            uint first = BinaryPrimitives.ReadUInt32LittleEndian(root.AsSpan(i + 20));
            long len = (long)BinaryPrimitives.ReadUInt64LittleEndian(root.AsSpan(i + 24));
            long bad = vol.BadBytes;
            var data = ReadAll(vol, g, Layout(g, new Entry("", false, false, first, Math.Min(len, (g.Clusters + 7L) / 8), false, null), out _));
            // unlesbare Stellen kämen als „frei“ an
            if (vol.BadBytes == bad && data.Length >= (g.Clusters + 7L) / 8) g.Bitmap = data.Length > len ? data[..(int)len] : data;
            break;
        }
        return g;
    }

    private static List<Entry> Parse(byte[] d)
    {
        var list = new List<Entry>();
        for (int i = 0; i + 32 <= d.Length; i += 32)
        {
            byte type = d[i];
            if (type == 0) break;
            if ((type & 0x7F) != 0x05) continue;
            bool deleted = type == 0x05;
            int sec = d[i + 1];
            if (sec is < 2 or > 18 || i + 32 * (sec + 1) > d.Length) continue;
            int s = i + 32;
            // gelöschte Sätze vollständig gelöscht, lebende vollständig lebend; gemischt = teils überschrieben
            if (d[s] != (deleted ? 0x40 : 0xC0)) continue;
            bool ok = true;
            var name = new StringBuilder();
            for (int k = 2; k <= sec && ok; k++)
            {
                int n = i + 32 * k;
                if (d[n] != (deleted ? 0x41 : 0xC1)) ok = false;
                else for (int c = 0; c < 15; c++) name.Append((char)BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(n + 2 + c * 2)));
            }
            int nameLen = d[s + 3];
            if (!ok || nameLen == 0 || nameLen > name.Length) continue;
            uint ts = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(i + 12));
            long size = (long)BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(s + 24));
            list.Add(new Entry(name.ToString(0, nameLen), (BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i + 4)) & 0x10) != 0, deleted,
                BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(s + 20)), size < 0 ? 0 : size, (d[s + 1] & 0x02) != 0,
                FatCommon.DosTime((ushort)(ts >> 16), (ushort)ts)));
            i += 32 * sec;
        }
        return list;
    }
}
