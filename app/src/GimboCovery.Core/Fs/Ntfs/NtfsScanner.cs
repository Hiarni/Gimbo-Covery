using System.Buffers.Binary;
using System.Text;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Fs.Ntfs;

/// <summary>Gelöschte Dateien auf NTFS: $MFT-Datensätze mit gelöschtem In-Use-Flag.</summary>
public static class NtfsScanner
{
    private const uint AttrStandardInfo = 0x10, AttrAttributeList = 0x20, AttrFileName = 0x30, AttrData = 0x80, AttrReparse = 0xC0, AttrEnd = 0xFFFFFFFF;
    private const long RootIndex = 5, BitmapIndex = 6, FirstUserIndex = 24;
    private const int Block = 1024;

    public static void Scan(BlockDevice vol, ScanContext ctx)
    {
        var v = NtfsVolume.Open(vol) ?? throw new InvalidDataException(L.T("Kein NTFS-Dateisystem.", "Not an NTFS file system."));
        var bitmap = v.LoadBitmap();
        var dirs = new Dictionary<long, (string Name, long Parent, ushort Seq, bool InUse)>();
        var files = new List<(long Index, Rec Rec)>();
        // zersplitterte Dateien: Name und Lauflisten verteilen sich auf weitere Datensätze
        var more = new Dictionary<long, List<Rec>>();
        long count = v.MftSize / v.RecordSize;
        using var mft = vol.Open(v.MftRuns, v.MftSize);
        var buf = new byte[Block * v.RecordSize];
        for (long first = 0; first < count; first += Block)
        {
            ctx.Token.ThrowIfCancellationRequested();
            int n = (int)Math.Min(Block, count - first);
            mft.Position = first * v.RecordSize;
            mft.ReadExactly(buf, 0, n * v.RecordSize);
            for (int i = 0; i < n; i++)
            {
                long index = first + i;
                var raw = buf.AsSpan(i * v.RecordSize, v.RecordSize);
                // benutzte Dateien braucht es nicht (die meisten): Flags vor dem teuren Auswerten prüfen
                if ((BinaryPrimitives.ReadUInt16LittleEndian(raw[0x16..]) & 3) == 1) continue;
                var r = Parse(raw);
                if (r is null) continue;
                if (r.BaseRef != 0)
                {
                    if (r.InUse || !r.HasData && r.Name is null && !r.Cloud) continue;
                    if (!more.TryGetValue(r.BaseRef, out var list)) more[r.BaseRef] = list = [];
                    list.Add(r);
                }
                else if (r.IsDir)
                {
                    if (r.Name is not null) dirs[index] = (r.Name, r.ParentRef, r.Seq, r.InUse);
                }
                else if (!r.InUse && index >= FirstUserIndex) files.Add((index, r));
            }
            ctx.Report(0.9 * (first + n) / count, L.T("Liest die MFT", "Reading the MFT"));
        }

        var paths = new Dictionary<long, string?>();
        foreach (var (index, r) in files)
        {
            ctx.Token.ThrowIfCancellationRequested();
            if (more.TryGetValue(index, out var parts)) Join(r, parts);
            if (r.Name is null || !r.HasData) continue;
            ctx.Add(ToFound(vol, v, r, Folder(r.ParentRef, dirs, paths), bitmap));
        }
        ctx.Report(1, L.T("Fertig", "Done"));
    }

    private static void Join(Rec r, List<Rec> parts)
    {
        // beim Löschen zählt NTFS die Sequenz hoch; andere Nummer = Rest einer früheren Datei auf demselben Platz
        var own = parts.Where(p => p.BaseSeq == r.Seq || p.BaseSeq == (ushort)(r.Seq - 1)).ToList();
        if (r.Name is null && own.Find(p => p.Name is not null) is { } n) (r.Name, r.ParentRef) = (n.Name, n.ParentRef);
        r.Cloud |= own.Exists(p => p.Cloud);
        if (r.Resident is not null) return;
        foreach (var p in own.Where(p => p.HasData).OrderBy(p => p.StartVcn))
        {
            if (p.StartVcn != r.Runs.Sum(x => x.Len)) continue; // Lücke: der Rest fehlt, Rate wertet das ab
            if (!r.HasData)
            {
                if (p.StartVcn != 0) return;
                (r.HasData, r.Size, r.Resident, r.Compressed, r.Encrypted) = (true, p.Size, p.Resident, p.Compressed, p.Encrypted);
            }
            r.Runs.AddRange(p.Runs);
        }
    }

    /// <summary>Freie Bereiche laut $Bitmap als Byte-Bereiche; null, wenn kein NTFS oder die Bitmap nicht lesbar ist.</summary>
    public static List<Extent>? FreeRanges(BlockDevice vol)
    {
        var v = NtfsVolume.Open(vol);
        var bits = v?.LoadBitmap();
        if (v is null || bits is null) return null;
        var list = new List<Extent>();
        long total = Math.Min(v.TotalClusters, (long)bits.Length * 8), c = 0;
        while (c < total)
        {
            if ((c & 7) == 0 && c + 8 <= total && bits[c >> 3] == 0xFF) { c += 8; continue; }
            if (Used(bits, c)) { c++; continue; }
            long start = c;
            while (c < total)
            {
                if ((c & 7) == 0 && c + 8 <= total && bits[c >> 3] == 0) { c += 8; continue; }
                if (Used(bits, c)) break;
                c++;
            }
            long len = Math.Min((c - start) * v.ClusterSize, vol.Length - start * v.ClusterSize);
            if (len > 0) list.Add(new Extent(start * v.ClusterSize, len));
        }
        return list;
    }

    private static bool Used(byte[] bits, long c) => (bits[c >> 3] & (1 << (int)(c & 7))) != 0;

    private static FoundFile ToFound(BlockDevice vol, NtfsVolume v, Rec r, string folder, byte[]? bitmap)
    {
        DateTime? modified = null;
        if (r.Modified > 0 && r.Modified < DateTime.MaxValue.ToFileTimeUtc()) modified = DateTime.FromFileTimeUtc(r.Modified).ToLocalTime();
        Func<Stream> open;
        Chance chance;
        string note = r.Compressed ? L.T("NTFS-komprimiert", "NTFS-compressed") : r.Encrypted ? L.T("verschlüsselt (EFS)", "encrypted (EFS)") : "";
        if (r.Resident is { } data)
        {
            open = () => new MemoryStream(data, false);
            chance = data.Length > 0 ? Chance.Good : Chance.Poor;
        }
        else
        {
            var ext = r.Runs.Select(x => x.Lcn < 0 ? new Extent(-1, x.Len * v.ClusterSize) : new Extent(x.Lcn * v.ClusterSize, x.Len * v.ClusterSize)).ToList();
            long size = r.Size;
            open = () => vol.Open(ext, size);
            bool missing = false;
            chance = r.Size == 0 ? Chance.Poor : Rate(r, v, bitmap, out missing);
            // nur online verfügbar (OneDrive) oder von Windows gepackt: hier liegt nichts, gelesen kämen lauter Nullen
            if (r.Size > 0 && r.Runs.Count > 0 && r.Runs.TrueForAll(x => x.Lcn < 0))
            {
                chance = Chance.Poor;
                note = L.T("Inhalt liegt nicht auf dem Laufwerk", "content is not on the drive");
            }
            else if (missing && !r.Compressed) note = L.T("nur teilweise auf dem Laufwerk", "only partly on the drive");
        }
        return new FoundFile
        {
            Name = r.Name!,
            Folder = folder,
            Size = r.Size,
            Modified = modified,
            Origin = Origin.Deleted,
            // shortcut: NTFS-komprimierte Dateien werden nicht entpackt, nur roh gerettet; Entpacken (LZNT1) nachrüsten, wenn es oft vorkommt
            Chance = r.Compressed || r.Encrypted ? Chance.Poor : chance,
            Note = note,
            Open = open,
        };
    }

    /// <summary>Nach dem Anteil inzwischen wieder belegter Cluster; <paramref name="missing"/>: ein Teil liegt nur in der Cloud.</summary>
    private static Chance Rate(Rec r, NtfsVolume v, byte[]? bitmap, out bool missing)
    {
        missing = false;
        long need = (r.Size + v.ClusterSize - 1) / v.ClusterSize, have = 0, used = 0;
        foreach (var (lcn, len) in r.Runs)
        {
            for (long c = 0; c < len && have < need; c++, have++)
            {
                if (lcn < 0)
                {
                    if (!r.Cloud) continue; // echte Sparse-Datei: Löcher sind Nullen
                    missing = true; // noch nicht heruntergeladen
                    used++;
                    continue;
                }
                long k = lcn + c;
                if (k >= v.TotalClusters || bitmap is null || (k >> 3) >= bitmap.Length || Used(bitmap, k)) used++;
            }
        }
        // Laufliste kürzer als die Datei (Rest in verlorenen Erweiterungsdatensätzen): fehlt etwas
        if (have < need) used += need - have;
        if (bitmap is null) return Chance.Unknown;
        return used == 0 ? Chance.Good : used * 10 >= need * 9 ? Chance.Poor : Chance.Partial;
    }

    /// <summary>Ordner über die Elternverweise; bricht die Kette, kommt der Rest unter „$Verwaist“.</summary>
    private static string Folder(long parentRef, Dictionary<long, (string Name, long Parent, ushort Seq, bool InUse)> dirs, Dictionary<long, string?> cache)
    {
        var names = new List<string>();
        var seen = new HashSet<long>();
        long reference = parentRef;
        string? baseFolder = null;
        while (true)
        {
            long index = reference & 0xFFFFFFFFFFFF;
            ushort seq = (ushort)(reference >> 48);
            if (index == RootIndex) { baseFolder = ""; break; }
            if (cache.TryGetValue(index, out var known) && known is not null && SeqOk(index, seq, dirs)) { baseFolder = known; break; }
            // NTFS zählt die Sequenz beim Löschen hoch: ein gelöschter Ordner trägt seq + 1
            if (!seen.Add(index) || !dirs.TryGetValue(index, out var d) || !SeqOk(index, seq, dirs) || names.Count > 255) break;
            names.Add(d.Name);
            reference = d.Parent;
        }
        names.Reverse();
        if (baseFolder is null) return string.Join('\\', names.Prepend(L.T("$Verwaist", "$Orphans")));
        string path = string.Join('\\', names.Prepend(baseFolder).Where(s => s.Length > 0));
        if (names.Count > 0) cache[parentRef & 0xFFFFFFFFFFFF] = path;
        return path;
    }

    private static bool SeqOk(long index, ushort seq, Dictionary<long, (string Name, long Parent, ushort Seq, bool InUse)> dirs) =>
        dirs.TryGetValue(index, out var d) && (seq == 0 || d.Seq == seq || (!d.InUse && d.Seq == (ushort)(seq + 1)));

    internal sealed class Rec
    {
        public bool InUse, IsDir, HasData, Compressed, Encrypted, Cloud;
        public ushort Seq, BaseSeq;
        public long BaseRef, ParentRef, Modified, Size, StartVcn;
        public string? Name;
        public byte NameSpace = 255;
        public byte[]? Resident;
        public List<(long Lcn, long Len)> Runs = [];
        public List<(uint Type, long Segment)>? AttrList;
    }

    /// <summary>Datensatz auswerten, Fixups an Ort und Stelle; null = leer oder beschädigt.</summary>
    internal static Rec? Parse(Span<byte> rec)
    {
        if (rec.Length < 48 || !rec[..4].SequenceEqual("FILE"u8) || !Fixup(rec)) return null;
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x16..]);
        var r = new Rec
        {
            InUse = (flags & 1) != 0,
            IsDir = (flags & 2) != 0,
            Seq = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x10..]),
            BaseRef = (long)(BinaryPrimitives.ReadUInt64LittleEndian(rec[0x20..]) & 0xFFFFFFFFFFFF),
            BaseSeq = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x26..]),
        };
        int used = (int)BinaryPrimitives.ReadUInt32LittleEndian(rec[0x18..]);
        int limit = used > 0 && used <= rec.Length ? used : rec.Length;
        int pos = BinaryPrimitives.ReadUInt16LittleEndian(rec[0x14..]);
        for (int guard = 0; pos + 16 <= limit && guard < 512; guard++)
        {
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(rec[pos..]);
            if (type == AttrEnd) break;
            uint len = BinaryPrimitives.ReadUInt32LittleEndian(rec[(pos + 4)..]);
            if (len < 16 || len > (uint)(limit - pos)) break;
            Attribute(rec.Slice(pos, (int)len), type, r);
            pos += (int)len;
        }
        return r;
    }

    private static void Attribute(ReadOnlySpan<byte> a, uint type, Rec r)
    {
        bool nonResident = a[8] != 0;
        int nameLen = a[9];
        if (!nonResident)
        {
            if (a.Length < 24) return;
            uint vlen = BinaryPrimitives.ReadUInt32LittleEndian(a[16..]);
            int vofs = BinaryPrimitives.ReadUInt16LittleEndian(a[20..]);
            if (vofs > a.Length || vlen > (uint)(a.Length - vofs)) return;
            var val = a.Slice(vofs, (int)vlen);
            switch (type)
            {
                case AttrStandardInfo when val.Length >= 16:
                    r.Modified = BinaryPrimitives.ReadInt64LittleEndian(val[8..]);
                    break;
                case AttrFileName when val.Length >= 66:
                    int n = val[64];
                    byte ns = val[65];
                    if (66 + n * 2 > val.Length) break;
                    // Win32-/POSIX-Name vor dem kurzen DOS-Namen (Namensraum 2)
                    if (r.Name is null || (r.NameSpace == 2 && ns != 2))
                    {
                        r.Name = Encoding.Unicode.GetString(val.Slice(66, n * 2));
                        r.NameSpace = ns;
                        r.ParentRef = BinaryPrimitives.ReadInt64LittleEndian(val);
                    }
                    break;
                case AttrReparse when val.Length >= 4:
                    // IO_REPARSE_TAG_CLOUD bis CLOUD_F: Platzhalter von OneDrive und anderen Cloud-Ordnern
                    r.Cloud = (BinaryPrimitives.ReadUInt32LittleEndian(val) & 0xFFFF0FFF) == 0x9000001A;
                    break;
                case AttrData when nameLen == 0:
                    r.HasData = true;
                    r.Resident = val.ToArray();
                    r.Size = val.Length;
                    break;
                case AttrAttributeList:
                    r.AttrList = [];
                    for (int p = 0; p + 26 <= val.Length;)
                    {
                        int l = BinaryPrimitives.ReadUInt16LittleEndian(val[(p + 4)..]);
                        if (l < 26) break;
                        r.AttrList.Add((BinaryPrimitives.ReadUInt32LittleEndian(val[p..]), (long)(BinaryPrimitives.ReadUInt64LittleEndian(val[(p + 16)..]) & 0xFFFFFFFFFFFF)));
                        p += l;
                    }
                    break;
            }
            return;
        }
        if (type != AttrData || nameLen != 0 || a.Length < 64) return;
        long startVcn = BinaryPrimitives.ReadInt64LittleEndian(a[16..]);
        int runOfs = BinaryPrimitives.ReadUInt16LittleEndian(a[32..]);
        if (!r.HasData) r.StartVcn = startVcn;
        r.HasData = true;
        if (startVcn == 0)
        {
            r.Size = BinaryPrimitives.ReadInt64LittleEndian(a[48..]);
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(a[12..]);
            r.Compressed = (flags & 0x00FF) != 0;
            r.Encrypted = (flags & 0x4000) != 0;
        }
        if (runOfs < a.Length) r.Runs.AddRange(DecodeRuns(a[runOfs..]));
    }

    internal static List<(long Lcn, long Len)> DecodeRuns(ReadOnlySpan<byte> runs)
    {
        var list = new List<(long, long)>();
        long lcn = 0;
        for (int p = 0; p < runs.Length && runs[p] != 0;)
        {
            int lenSize = runs[p] & 0xF, offSize = runs[p] >> 4;
            if (lenSize == 0 || lenSize > 8 || offSize > 8 || p + 1 + lenSize + offSize > runs.Length) break;
            long length = 0;
            for (int i = 0; i < lenSize; i++) length |= (long)runs[p + 1 + i] << (8 * i);
            if (length <= 0) break;
            if (offSize == 0) list.Add((-1, length));
            else
            {
                long off = 0;
                for (int i = 0; i < offSize; i++) off |= (long)runs[p + 1 + lenSize + i] << (8 * i);
                int shift = 64 - 8 * offSize;
                lcn += (off << shift) >> shift; // Vorzeichen erweitern
                list.Add((lcn, length));
            }
            p += 1 + lenSize + offSize;
        }
        return list;
    }

    /// <summary>Update-Sequenz zurückspielen (letzte zwei Bytes jedes Sektors); false = beschädigt.</summary>
    internal static bool Fixup(Span<byte> rec)
    {
        int usaOfs = BinaryPrimitives.ReadUInt16LittleEndian(rec[4..]);
        int usaCount = BinaryPrimitives.ReadUInt16LittleEndian(rec[6..]);
        if (usaCount < 2 || usaOfs + usaCount * 2 > rec.Length) return false;
        int stride = rec.Length / (usaCount - 1);
        if (stride < 256) return false;
        ushort usn = BinaryPrimitives.ReadUInt16LittleEndian(rec[usaOfs..]);
        for (int i = 1; i < usaCount; i++)
        {
            int end = i * stride - 2;
            if (end + 2 > rec.Length || BinaryPrimitives.ReadUInt16LittleEndian(rec[end..]) != usn) return false;
            rec[end] = rec[usaOfs + i * 2];
            rec[end + 1] = rec[usaOfs + i * 2 + 1];
        }
        return true;
    }

    private sealed class NtfsVolume
    {
        public required BlockDevice Dev;
        public int ClusterSize, RecordSize;
        public long TotalClusters, MftSize;
        public List<Extent> MftRuns = [];

        public static NtfsVolume? Open(BlockDevice dev)
        {
            var b = dev.Read(0, 512);
            if (Partitions.Detect(b) != FsType.Ntfs) return null;
            int bps = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(11));
            int spcRaw = b[13];
            long spc = spcRaw <= 0x80 ? spcRaw : 1L << (256 - spcRaw);
            sbyte rs = (sbyte)b[0x40];
            long cluster = bps * spc;
            if (bps is < 256 or > 4096 || spc == 0 || cluster > 1 << 21) return null;
            int recSize = rs > 0 ? (int)(rs * cluster) : 1 << -rs;
            if (recSize is < 256 or > 65536) return null;
            var v = new NtfsVolume
            {
                Dev = dev,
                ClusterSize = (int)cluster,
                RecordSize = recSize,
                TotalClusters = BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(0x28)) / spc,
            };
            long mftLcn = BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(0x30));
            var r0 = Parse(dev.Read(mftLcn * cluster, recSize));
            if (r0 is null || r0.Runs.Count == 0) return null;
            v.MftSize = r0.Size;
            var runs = new List<(long Lcn, long Len)>(r0.Runs);
            v.MftRuns = v.ToExtents(runs);
            // stark zersplitterte $MFT: weitere Lauflisten stehen in Erweiterungsdatensätzen (in der Attributliste)
            foreach (var seg in r0.AttrList?.Where(x => x.Type == AttrData && x.Segment != 0).Select(x => x.Segment).Distinct() ?? [])
            {
                var ext = v.Record(seg);
                if (ext is not null) runs.AddRange(ext.Runs);
            }
            v.MftRuns = v.ToExtents(runs);
            return v;
        }

        private List<Extent> ToExtents(List<(long Lcn, long Len)> runs) =>
            runs.Select(x => x.Lcn < 0 ? new Extent(-1, x.Len * ClusterSize) : new Extent(x.Lcn * ClusterSize, x.Len * ClusterSize)).ToList();

        public Rec? Record(long index)
        {
            using var s = Dev.Open(MftRuns, MftRuns.Sum(e => e.Length));
            if ((index + 1) * RecordSize > s.Length) return null;
            s.Position = index * RecordSize;
            var buf = new byte[RecordSize];
            s.ReadExactly(buf);
            return Parse(buf);
        }

        /// <summary>Inhalt von $Bitmap (ein Bit je Cluster, 1 = belegt); null, wenn nicht lesbar.</summary>
        public byte[]? LoadBitmap()
        {
            var r = Record(BitmapIndex);
            if (r is null || !r.InUse) return null;
            if (r.Resident is { } res) return res;
            long size = Math.Min(r.Size, (TotalClusters + 7) / 8);
            if (size <= 0 || size > int.MaxValue) return null;
            using var s = (ExtentStream)Dev.Open(ToExtents(r.Runs), size);
            var bits = new byte[size];
            s.ReadExactly(bits);
            // unlesbare Stellen kämen als „frei“ an
            return s.BadBytes == 0 ? bits : null;
        }
    }
}
