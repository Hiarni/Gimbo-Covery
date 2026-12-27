using System.Buffers.Binary;
using System.Text;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Fs.Ntfs;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Tests;

public class NtfsTests
{
    private const int Cluster = 4096, Rec = 1024, MftLcn = 4, Records = 64, Clusters = 100, BitmapLcn = 20;

    /// <summary>Kleines NTFS: 100 Cluster à 4 KB, MFT ab Cluster 4, $Bitmap in Cluster 20, ein paar gelöschte Dateien.</summary>
    private static byte[] BuildImage()
    {
        var img = new byte[Clusters * Cluster];
        var b = img.AsSpan(0, 512);
        "NTFS    "u8.CopyTo(b[3..]);
        BinaryPrimitives.WriteUInt16LittleEndian(b[11..], 512);
        b[13] = 8;
        BinaryPrimitives.WriteInt64LittleEndian(b[0x28..], Clusters * 8);
        BinaryPrimitives.WriteInt64LittleEndian(b[0x30..], MftLcn);
        b[0x40] = 0xF6; // 2^10 = 1024 Bytes je Datensatz
        b[510] = 0x55;
        b[511] = 0xAA;

        void Put(int index, byte[] rec) => rec.CopyTo(img, MftLcn * Cluster + index * Rec);
        Put(0, Record(1, 1, 0, NonResData([(MftLcn, Records * Rec / Cluster)], Records * Rec)));
        Put(5, Record(3, 5, 0, FileName(5, 5, ".")));
        Put(6, Record(1, 6, 0, NonResData([(BitmapLcn, 1)], (Clusters + 7) / 8)));
        // Bitmap: 0–20 belegt (System), 50–53 wieder belegt, 60 belegt
        var bits = new bool[Clusters];
        for (int c = 0; c <= BitmapLcn; c++) bits[c] = true;
        for (int c = 50; c <= 53; c++) bits[c] = true;
        bits[60] = true;
        for (int c = 0; c < Clusters; c++) if (bits[c]) img[BitmapLcn * Cluster + c / 8] |= (byte)(1 << (c % 8));

        long Ref(long index, ushort seq) => index | (long)seq << 48;
        // gelöschter Ordner „Urlaub“ (Sequenz beim Löschen von 2 auf 3 hochgezählt)
        Put(30, Record(2, 3, 0, FileName(Ref(5, 5), 30, "Urlaub")));
        Put(31, Record(0, 1, 0, StdInfo(new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc)), FileName(Ref(30, 2), 31, "notiz.txt"), ResData("Hallo"u8.ToArray())));
        var photo = Enumerable.Range(0, 6000).Select(i => (byte)(i * 7)).ToArray();
        photo.CopyTo(img, 40 * Cluster);
        Put(32, Record(0, 1, 0, FileName(Ref(30, 2), 32, "FOTO~1.JPG", 2), FileName(Ref(30, 2), 32, "foto.jpg", 1), NonResData([(40, 2)], photo.Length)));
        Put(33, Record(0, 1, 0, FileName(Ref(5, 5), 33, "alt.bin"), NonResData([(50, 4)], 4 * Cluster)));
        Put(34, Record(0, 1, 0, FileName(Ref(5, 5), 34, "halb.bin"), NonResData([(60, 2)], 2 * Cluster)));
        Put(35, Record(1, 1, 0, FileName(Ref(5, 5), 35, "lebt.txt"), ResData("da"u8.ToArray())));
        Put(36, Record(0, 1, 0, FileName(Ref(99, 1), 36, "weg.txt"), ResData("x"u8.ToArray())));
        return img;
    }

    private static byte[] Record(ushort flags, ushort seq, long baseRef, params byte[][] attrs)
    {
        var r = new byte[Rec];
        "FILE"u8.CopyTo(r);
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(4), 0x30);
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(6), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(0x10), seq);
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(0x14), 0x38);
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(0x16), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(0x1C), Rec);
        BinaryPrimitives.WriteInt64LittleEndian(r.AsSpan(0x20), baseRef);
        int pos = 0x38;
        foreach (var a in attrs)
        {
            a.CopyTo(r, pos);
            pos += a.Length;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(pos), 0xFFFFFFFF);
        BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(0x18), (uint)(pos + 8));
        // Update-Sequenz: Sektorenden sichern und durch die Nummer ersetzen
        const ushort usn = 0x4242;
        BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(0x30), usn);
        for (int i = 1; i <= 2; i++)
        {
            int end = i * 512 - 2;
            r[0x30 + i * 2] = r[end];
            r[0x30 + i * 2 + 1] = r[end + 1];
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(end), usn);
        }
        return r;
    }

    private static byte[] Resident(uint type, byte[] value)
    {
        int len = (24 + value.Length + 7) & ~7;
        var a = new byte[len];
        BinaryPrimitives.WriteUInt32LittleEndian(a, type);
        BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(4), (uint)len);
        BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(10), 0x18);
        BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(16), (uint)value.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(20), 0x18);
        value.CopyTo(a, 24);
        return a;
    }

    private static byte[] StdInfo(DateTime modified)
    {
        var v = new byte[48];
        BinaryPrimitives.WriteInt64LittleEndian(v.AsSpan(8), modified.ToFileTimeUtc());
        return Resident(0x10, v);
    }

    private static byte[] FileName(long parent, long _, string name, byte ns = 1)
    {
        var n = Encoding.Unicode.GetBytes(name);
        var v = new byte[66 + n.Length];
        BinaryPrimitives.WriteInt64LittleEndian(v, parent);
        v[64] = (byte)name.Length;
        v[65] = ns;
        n.CopyTo(v, 66);
        return Resident(0x30, v);
    }

    private static byte[] ResData(byte[] data) => Resident(0x80, data);

    private static byte[] NonResData((long Lcn, long Len)[] runs, long size)
    {
        var rl = new List<byte>();
        long prev = 0;
        foreach (var (lcn, len) in runs)
        {
            var l = BitConverter.GetBytes(len).Take(2).ToArray();
            var o = BitConverter.GetBytes(lcn - prev).Take(4).ToArray(); // 4 Bytes mit Vorzeichen reichen für das kleine Abbild
            prev = lcn;
            rl.Add(0x42);
            rl.AddRange(l);
            rl.AddRange(o);
        }
        rl.Add(0);
        int len2 = (64 + rl.Count + 7) & ~7;
        var a = new byte[len2];
        BinaryPrimitives.WriteUInt32LittleEndian(a, 0x80);
        BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(4), (uint)len2);
        a[8] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(10), 0x40);
        BinaryPrimitives.WriteInt64LittleEndian(a.AsSpan(24), runs.Sum(r => r.Len) - 1);
        BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(32), 0x40);
        BinaryPrimitives.WriteInt64LittleEndian(a.AsSpan(40), runs.Sum(r => r.Len) * Cluster);
        BinaryPrimitives.WriteInt64LittleEndian(a.AsSpan(48), size);
        BinaryPrimitives.WriteInt64LittleEndian(a.AsSpan(56), size);
        rl.ToArray().CopyTo(a, 64);
        return a;
    }

    private static List<FoundFile> ScanAll(BlockDevice dev)
    {
        var found = new List<FoundFile>();
        NtfsScanner.Scan(dev, new ScanContext(found.Add));
        return found;
    }

    private static byte[] ReadAll(FoundFile f)
    {
        using var s = f.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    [Fact]
    public void FindsDeletedFilesWithPathsContentAndChance()
    {
        var img = BuildImage();
        var found = ScanAll(new MemoryDevice(img)).ToDictionary(f => f.Name);

        Assert.Equal(["alt.bin", "foto.jpg", "halb.bin", "notiz.txt", "weg.txt"], found.Keys.Order());
        Assert.DoesNotContain("lebt.txt", found.Keys);
        Assert.DoesNotContain("Urlaub", found.Keys);

        var note = found["notiz.txt"];
        Assert.Equal("Urlaub", note.Folder);
        Assert.Equal("Hallo", Encoding.ASCII.GetString(ReadAll(note)));
        Assert.Equal(Chance.Good, note.Chance);
        Assert.Equal(Origin.Deleted, note.Origin);
        Assert.Equal(new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc).ToLocalTime(), note.Modified);

        var photo = found["foto.jpg"];
        Assert.Equal("Urlaub", photo.Folder);
        Assert.Equal(6000, photo.Size);
        Assert.Equal(img.AsSpan(40 * Cluster, 6000).ToArray(), ReadAll(photo));
        Assert.Equal(Chance.Good, photo.Chance);

        Assert.Equal("", found["alt.bin"].Folder);
        Assert.Equal(Chance.Poor, found["alt.bin"].Chance);
        Assert.Equal(Chance.Partial, found["halb.bin"].Chance);
        Assert.Equal(L.T("$Verwaist", "$Orphans"), found["weg.txt"].Folder);
    }

    [Fact]
    public void ContentThatIsNotThereIsNotRatedGood()
    {
        var img = BuildImage();
        void Put(int index, byte[] rec) => rec.CopyTo(img, MftLcn * Cluster + index * Rec);
        var root = 5 | 5L << 48;
        var hole = NonResData([(40, 2)], 6000);
        // Lauf ohne Clusternummer = Loch (OneDrive „nur online“, compact /exe)
        new byte[] { 0x02, 2, 0, 0 }.CopyTo(hole, 64);
        Put(37, Record(0, 1, 0, FileName(root, 37, "online.jpg"), hole));
        var efs = NonResData([(40, 2)], 6000);
        efs[13] = 0x40;
        Put(38, Record(0, 1, 0, FileName(root, 38, "geheim.docx"), efs));
        var found = ScanAll(new MemoryDevice(img));
        foreach (var name in new[] { "online.jpg", "geheim.docx" })
        {
            var f = Assert.Single(found, x => x.Name == name);
            Assert.Equal(Chance.Poor, f.Chance);
            Assert.NotEmpty(f.Note);
        }
    }

    [Theory]
    [InlineData(0x9000001Au, Chance.Partial)]
    [InlineData(0x9000601Au, Chance.Partial)]
    [InlineData(0u, Chance.Good)] // echte Sparse-Datei: Löcher sind Nullen
    public void PartlyDownloadedCloudFileIsPartial(uint tag, Chance expected)
    {
        var img = BuildImage();
        void Put(int index, byte[] rec) => rec.CopyTo(img, MftLcn * Cluster + index * Rec);
        var root = 5 | 5L << 48;
        var data = NonResData([(40, 2)], 4 * Cluster);
        new byte[] { 0x11, 2, 40, 0x01, 2, 0, 0 }.CopyTo(data, 64); // 2 Cluster echt, 2 als Loch
        var reparse = Resident(0xC0, [.. BitConverter.GetBytes(tag), 0, 0, 0, 0]);
        Put(37, Record(0, 1, 0, FileName(root, 37, "wolke.jpg"), data, reparse));
        var f = Assert.Single(ScanAll(new MemoryDevice(img)), x => x.Name == "wolke.jpg");
        Assert.Equal(expected, f.Chance);
        Assert.Equal(expected == Chance.Partial, f.Note.Length > 0);
    }

    [Theory]
    [InlineData(false, false)] // Loch erst hinter dem Dateiende
    [InlineData(true, false)] // NTFS-komprimiert: Löcher gehören dazu
    [InlineData(false, true)] // Reparse-Punkt in eigenem Datensatz
    public void CloudNoteOnlyWhenContentIsMissing(bool compressed, bool separate)
    {
        var img = BuildImage();
        void Put(int index, byte[] rec) => rec.CopyTo(img, MftLcn * Cluster + index * Rec);
        var root = 5 | 5L << 48;
        var data = NonResData([(40, 2)], (compressed || separate ? 4 : 2) * Cluster);
        new byte[] { 0x11, 2, 40, 0x01, 2, 0, 0 }.CopyTo(data, 64); // 2 Cluster echt, 2 als Loch
        if (compressed) data[12] = 1;
        var reparse = Resident(0xC0, [.. BitConverter.GetBytes(0x9000001Au), 0, 0, 0, 0]);
        var name = FileName(root, 37, "wolke.jpg");
        if (separate)
        {
            Put(37, Record(0, 1, 0, name, data));
            Put(38, Record(0, 1, 37 | 1L << 48, reparse));
        }
        else Put(37, Record(0, 1, 0, name, data, reparse));
        var f = Assert.Single(ScanAll(new MemoryDevice(img)), x => x.Name == "wolke.jpg");
        Assert.Equal(separate ? Chance.Partial : compressed ? Chance.Poor : Chance.Good, f.Chance);
        Assert.Equal(separate ? L.T("nur teilweise auf dem Laufwerk", "only partly on the drive") : compressed ? L.T("NTFS-komprimiert", "NTFS-compressed") : "", f.Note);
    }

    [Fact]
    public void ScatteredFileIsJoinedFromItsRecords()
    {
        var img = BuildImage();
        void Put(int index, byte[] rec) => rec.CopyTo(img, MftLcn * Cluster + index * Rec);
        byte[] Later(byte[] a, long vcn)
        {
            BitConverter.GetBytes(vcn).CopyTo(a, 16);
            return a;
        }
        var data = Enumerable.Range(0, 3 * Cluster).Select(i => (byte)(i * 3 + i / 256)).ToArray();
        data.AsSpan(0, Cluster).CopyTo(img.AsSpan(41 * Cluster));
        data.AsSpan(Cluster, Cluster).CopyTo(img.AsSpan(44 * Cluster));
        data.AsSpan(2 * Cluster).CopyTo(img.AsSpan(42 * Cluster));
        Put(37, Record(0, 3, 0, FileName(5 | 5L << 48, 37, "film.mp4")));
        // Reihenfolge vertauscht, dazu ein Rest einer früheren Datei auf demselben Platz
        Put(38, Record(0, 2, 37 | 2L << 48, Later(NonResData([(42, 1)], 0), 2)));
        Put(39, Record(0, 2, 37 | 2L << 48, NonResData([(41, 1), (44, 1)], data.Length)));
        Put(29, Record(0, 2, 37 | 9L << 48, NonResData([(46, 1)], 99)));
        var f = Assert.Single(ScanAll(new MemoryDevice(img)), x => x.Name == "film.mp4");
        Assert.Equal((data.Length, Chance.Good), (f.Size, f.Chance));
        Assert.Equal(data, ReadAll(f));
    }

    [Fact]
    public void UnreadableBitmapMeansUnknown()
    {
        var dev = new BadDevice(BuildImage(), new Extent(BitmapLcn * Cluster, 512));
        Assert.Null(NtfsScanner.FreeRanges(dev));
        Assert.Equal(Chance.Unknown, Assert.Single(ScanAll(dev), x => x.Name == "foto.jpg").Chance);
    }

    [Fact]
    public void FreeRangesFollowTheBitmap()
    {
        var free = NtfsScanner.FreeRanges(new MemoryDevice(BuildImage()));
        Assert.NotNull(free);
        Assert.Equal([new Extent(21L * Cluster, 29L * Cluster), new Extent(54L * Cluster, 6L * Cluster), new Extent(61L * Cluster, 39L * Cluster)], free);
    }

    [Fact]
    public void BrokenRecordIsSkipped()
    {
        var img = BuildImage();
        img[MftLcn * Cluster + 31 * Rec + 510] ^= 0xFF; // Sektorende passt nicht mehr zur Update-Sequenz
        var names = ScanAll(new MemoryDevice(img)).Select(f => f.Name).ToList();
        Assert.DoesNotContain("notiz.txt", names);
        Assert.Contains("foto.jpg", names);
    }

    [Fact]
    public void NotNtfsReturnsNull() => Assert.Null(NtfsScanner.FreeRanges(new MemoryDevice(new byte[8192])));

    [SkippableFact]
    public void RealImage()
    {
        var dir = Environment.GetEnvironmentVariable("GIMBO_TEST_IMAGES");
        Skip.If(string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, "ntfs.vhd")), "GIMBO_TEST_IMAGES mit ntfs.vhd fehlt");
        using var disk = FileDevice.Open(Path.Combine(dir!, "ntfs.vhd"));
        var part = Partitions.Read(disk).First(p => Partitions.Detect(disk.Slice(p.Offset, p.Length)) == FsType.Ntfs);
        var found = ScanAll(disk.Slice(part.Offset, part.Length));
        foreach (var f in found) Console.WriteLine($"{f.FullPath} {f.Size} {f.Chance}");
        Assert.NotEmpty(found);
    }
}
