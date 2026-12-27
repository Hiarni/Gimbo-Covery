using System.Buffers.Binary;
using System.Text;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Fs.Fat;
using GimboCovery.Core.Model;

namespace GimboCovery.Core.Tests;

public class FatTests
{
    private const int Cs = 512; // Clustergröße in allen Testabbildern
    private const uint FatEoc = 0x0FFFFFFF;

    private static byte[] Pattern(int len, byte seed) => Enumerable.Range(0, len).Select(i => (byte)(i * 7 + seed)).ToArray();

    private static List<FoundFile> ScanAll(BlockDevice dev, Action<BlockDevice, ScanContext> scan)
    {
        var list = new List<FoundFile>();
        scan(dev, new ScanContext(list.Add));
        return list;
    }

    private static byte[] ReadAll(FoundFile f)
    {
        using var s = f.Open();
        var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private sealed class FatImage
    {
        public readonly byte[] D;
        private readonly bool _fat32;
        private readonly int _reserved, _fatSectors;
        public readonly long RootOffset, DataOffset;

        public FatImage(bool fat32, int sectors = 4096)
        {
            D = new byte[sectors * 512];
            _fat32 = fat32;
            _reserved = fat32 ? 32 : 1;
            _fatSectors = fat32 ? sectors / 128 : 16;
            int rootEntries = fat32 ? 0 : 512;
            var b = D.AsSpan(0, 512);
            b[0] = 0xEB;
            BinaryPrimitives.WriteUInt16LittleEndian(b[11..], 512);
            b[13] = 1;
            BinaryPrimitives.WriteUInt16LittleEndian(b[14..], (ushort)_reserved);
            b[16] = 2;
            BinaryPrimitives.WriteUInt16LittleEndian(b[17..], (ushort)rootEntries);
            if (fat32)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(b[32..], (uint)sectors);
                BinaryPrimitives.WriteUInt32LittleEndian(b[36..], (uint)_fatSectors);
                BinaryPrimitives.WriteUInt32LittleEndian(b[44..], 2);
                "FAT32   "u8.CopyTo(b[82..]);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(b[19..], 4096);
                BinaryPrimitives.WriteUInt16LittleEndian(b[22..], (ushort)_fatSectors);
                "FAT16   "u8.CopyTo(b[54..]);
            }
            b[510] = 0x55;
            b[511] = 0xAA;
            long fatEnd = (_reserved + 2L * _fatSectors) * 512;
            RootOffset = fat32 ? fatEnd : fatEnd;
            DataOffset = fatEnd + rootEntries * 32L;
            if (fat32)
            {
                RootOffset = Cl(2);
                SetFat(2, FatEoc);
            }
            SetFat(0, 0x0FFFFFF8);
            SetFat(1, FatEoc);
        }

        public long Cl(uint c) => DataOffset + (c - 2L) * Cs;

        public void SetFat(uint c, uint v)
        {
            for (int f = 0; f < 2; f++)
            {
                long at = (_reserved + (long)f * _fatSectors) * 512;
                if (_fat32) BinaryPrimitives.WriteUInt32LittleEndian(D.AsSpan((int)(at + c * 4)), v);
                else BinaryPrimitives.WriteUInt16LittleEndian(D.AsSpan((int)(at + c * 2)), (ushort)v);
            }
        }

        public void Put(long offset, byte[] data) => data.CopyTo(D, offset);

        public void Dir(long offset, params byte[][][] entries) => Put(offset, entries.SelectMany(e => e).SelectMany(e => e).ToArray());
    }

    private static byte Sum(byte[] shortName)
    {
        byte sum = 0;
        foreach (byte c in shortName) sum = (byte)(((sum & 1) << 7) + (sum >> 1) + c);
        return sum;
    }

    /// <summary>Verzeichniseintrag mit optionalem langen Namen; gelöscht = 0xE5 in allen Teilen, wie Windows es macht.</summary>
    private static byte[][] FatEntry(string shortName, string? longName, byte attr, uint cluster, uint size, bool deleted)
    {
        var sn = Encoding.ASCII.GetBytes(shortName.PadRight(11));
        var list = new List<byte[]>();
        if (longName is not null)
        {
            var chars = (longName + "\0").PadRight((longName.Length / 13 + 1) * 13, '￿');
            int parts = chars.Length / 13;
            for (int p = parts; p >= 1; p--)
            {
                var e = new byte[32];
                e[0] = deleted ? (byte)0xE5 : (byte)(p | (p == parts ? 0x40 : 0));
                e[11] = 0x0F;
                e[13] = Sum(sn);
                var part = chars.Substring((p - 1) * 13, 13);
                int k = 0;
                foreach (var (off, n) in new[] { (1, 5), (14, 6), (28, 2) })
                    for (int j = 0; j < n; j++, k++) BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(off + j * 2), part[k]);
                list.Add(e);
            }
        }
        var s = new byte[32];
        sn.CopyTo(s, 0);
        if (deleted) s[0] = 0xE5;
        s[11] = attr;
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(20), (ushort)(cluster >> 16));
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(26), (ushort)cluster);
        BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(28), size);
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(24), (ushort)((2024 - 1980) << 9 | 7 << 5 | 15)); // 15.07.2024
        BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(22), (ushort)(10 << 11 | 30 << 5));
        list.Add(s);
        return [.. list];
    }

    private static (FatImage Img, byte[] Photo, byte[] Letter) BuildFat(bool fat32)
    {
        var img = new FatImage(fat32);
        var photo = Pattern(700, 1);
        var letter = Encoding.ASCII.GetBytes("Liebe Oma, danke!!!!");
        img.Put(img.Cl(3), "hallo"u8.ToArray());
        img.SetFat(3, FatEoc);
        img.Put(img.Cl(5), photo);
        img.Dir(img.Cl(10),
            FatEntry(".", null, 0x10, 10, 0, false), FatEntry("..", null, 0x10, 0, 0, false),
            FatEntry("BRIEFA~1TXT", "Brief an Oma.txt", 0x20, 11, 20, true));
        img.Put(img.Cl(11), letter);
        img.Put(img.Cl(20), Pattern(1024, 9));
        img.SetFat(20, FatEoc); // schon von einer neuen Datei belegt
        img.SetFat(30, FatEoc);
        img.Dir(img.Cl(30), FatEntry(".", null, 0x10, 30, 0, false), FatEntry("..", null, 0x10, 0, 0, false), FatEntry("A       TXT", null, 0x20, 31, 3, true));
        img.Put(img.Cl(31), "abc"u8.ToArray());
        img.Dir(img.RootOffset,
            FatEntry("KEEP    TXT", null, 0x20, 3, 5, false),
            FatEntry("URLAUB~1JPG", "Urlaubsfoto 2024.jpg", 0x20, 5, 700, true),
            FatEntry("ALTERO~1   ", "Alter Ordner", 0x10, 10, 0, true),
            FatEntry("X       BIN", null, 0x20, 20, 1024, true),
            FatEntry("LIVE       ", null, 0x10, 30, 0, false));
        return (img, photo, letter);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fat_finds_deleted_files_with_names_folders_and_chance(bool fat32)
    {
        var (img, photo, letter) = BuildFat(fat32);
        var dev = new MemoryDevice(img.D);
        Assert.Equal(fat32 ? FsType.Fat32 : FsType.Fat16, Partitions.Detect(dev));
        var found = ScanAll(dev, FatScanner.Scan).ToDictionary(f => f.FullPath);

        Assert.Equal(["Alter Ordner\\Brief an Oma.txt", "LIVE\\_.TXT", "Urlaubsfoto 2024.jpg", "_.BIN"], found.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(photo, ReadAll(found["Urlaubsfoto 2024.jpg"]));
        Assert.Equal(Chance.Good, found["Urlaubsfoto 2024.jpg"].Chance);
        Assert.Equal(new DateTime(2024, 7, 15, 10, 30, 0), found["Urlaubsfoto 2024.jpg"].Modified);
        Assert.Equal(letter, ReadAll(found["Alter Ordner\\Brief an Oma.txt"]));
        Assert.Equal(Chance.Partial, found["_.BIN"].Chance);
        Assert.Equal("abc"u8.ToArray(), ReadAll(found["LIVE\\_.TXT"]));
        Assert.All(found.Values, f => Assert.Equal(Origin.Deleted, f.Origin));

        var free = FatScanner.FreeRanges(dev)!;
        bool IsFree(uint c) => free.Any(r => img.Cl(c) >= r.Offset && img.Cl(c) < r.Offset + r.Length);
        Assert.False(IsFree(3));
        Assert.False(IsFree(20));
        Assert.False(IsFree(30));
        Assert.True(IsFree(5));
        Assert.True(IsFree(21));
    }

    [Fact]
    public void Fat32_finds_the_start_cluster_whose_upper_half_windows_erased()
    {
        const uint high = 70_000;
        var img = new FatImage(true, 150_000);
        byte[] Jpg(byte seed) => [0xFF, 0xD8, 0xFF, 0xE0, .. Pattern(600, seed)];
        byte[][] Erased(string name, byte attr, uint cluster, uint size)
        {
            var e = FatEntry(name, null, attr, cluster, size, true);
            e[^1][20] = e[^1][21] = 0;
            return e;
        }
        img.Put(img.Cl(high), Jpg(1));
        img.Put(img.Cl(high - 65536), Pattern(600, 9)); // dort zeigt der Eintrag hin: Fremdes
        img.Put(img.Cl(high + 10), Jpg(2));
        img.Put(img.Cl(high + 10 - 65536), Jpg(3));
        img.Dir(img.Cl(high + 20), FatEntry(".", null, 0x10, high + 20, 0, false), FatEntry("..", null, 0x10, 0, 0, false), Erased("INNEN   JPG", 0x20, high, 604));
        img.Dir(img.RootOffset, Erased("EINDEUT JPG", 0x20, high, 604), Erased("ZWEI    JPG", 0x20, high + 10, 604), Erased("OHNE    DAT", 0x20, high, 604), Erased("ORDNER     ", 0x10, high + 20, 0));
        var found = ScanAll(new MemoryDevice(img.D), FatScanner.Scan);
        var one = found.Single(f => f.Name == "_INDEUT.JPG");
        Assert.Equal(Chance.Good, one.Chance);
        Assert.Equal(Jpg(1), ReadAll(one));
        Assert.Equal(Chance.Unknown, found.Single(f => f.Name == "_WEI.JPG").Chance);
        Assert.Equal(Chance.Unknown, found.Single(f => f.Name == "_HNE.DAT").Chance);
        Assert.Equal(Jpg(1), ReadAll(found.Single(f => f.Name == "_NNEN.JPG")));
        // der wahre Cluster ist heute belegt, auf dem anderen passenden liegt frei ein fremdes Foto
        img.SetFat(high + 10, 0x0FFFFFFF);
        found = ScanAll(new MemoryDevice(img.D), FatScanner.Scan);
        Assert.Equal(Chance.Unknown, found.Single(f => f.Name == "_WEI.JPG").Chance);
        // gleiche Lage, aber der freie Fund endet genau dort, wo die gesuchte Datei endet: das ist sie
        img.Put(img.Cl(high + 10), Jpg(2));
        img.SetFat(high + 10, 0);
        img.SetFat(high + 10 - 65536, 0x0FFFFFFF);
        img.Put(img.Cl(high + 10) + 602, [0xFF, 0xD9]);
        found = ScanAll(new MemoryDevice(img.D), FatScanner.Scan);
        Assert.Equal(Chance.Good, found.Single(f => f.Name == "_WEI.JPG").Chance);
    }

    [Fact]
    public void Fat_uses_the_second_table_when_the_first_is_unreadable()
    {
        var (img, _, _) = BuildFat(true);
        var first = new Extent(32 * 512, 512);
        var free = FatScanner.FreeRanges(new MemoryDevice(img.D));
        Assert.Equal(free, FatScanner.FreeRanges(new BadDevice(img.D, first)));
        var both = new BadDevice(img.D, first, new Extent(64 * 512, 512));
        Assert.Null(FatScanner.FreeRanges(both));
        Assert.DoesNotContain(ScanAll(both, FatScanner.Scan), f => f.Chance == Chance.Good);
    }

    [Fact]
    public void Fat_skips_deleted_folder_whose_cluster_was_reused()
    {
        var (img, _, _) = BuildFat(true);
        img.SetFat(10, FatEoc); // Cluster des gelöschten Ordners gehört jetzt jemand anderem
        var found = ScanAll(new MemoryDevice(img.D), FatScanner.Scan);
        Assert.DoesNotContain(found, f => f.Folder == "Alter Ordner");
    }

    [Fact]
    public void Fat_cancels()
    {
        var (img, _, _) = BuildFat(true);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => FatScanner.Scan(new MemoryDevice(img.D), new ScanContext(_ => { }, cts.Token)));
    }

    /// <summary>exFAT mit 512-Byte-Clustern: FAT ab Sektor 24, Clusterbereich ab Sektor 64, Belegung in Cluster 2, Wurzel in Cluster 4.</summary>
    private sealed class ExFatImage
    {
        public readonly byte[] D = new byte[4064 * 512];
        private const uint Clusters = 4000;

        public ExFatImage()
        {
            var b = D.AsSpan(0, 512);
            b[0] = 0xEB;
            "EXFAT   "u8.CopyTo(b[3..]);
            BinaryPrimitives.WriteUInt64LittleEndian(b[72..], 4064);
            BinaryPrimitives.WriteUInt32LittleEndian(b[80..], 24);
            BinaryPrimitives.WriteUInt32LittleEndian(b[84..], 32);
            BinaryPrimitives.WriteUInt32LittleEndian(b[88..], 64);
            BinaryPrimitives.WriteUInt32LittleEndian(b[92..], Clusters);
            BinaryPrimitives.WriteUInt32LittleEndian(b[96..], 4);
            b[108] = 9;
            b[109] = 0;
            b[110] = 1;
            b[510] = 0x55;
            b[511] = 0xAA;
            foreach (uint c in new uint[] { 2, 3, 4 })
            {
                SetFat(c, 0xFFFFFFFF);
                Use(c);
            }
        }

        public long Cl(uint c) => 64 * 512 + (c - 2L) * Cs;
        public void SetFat(uint c, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(D.AsSpan((int)(24 * 512 + c * 4)), v);
        public void Use(uint c) => D[Cl(2) + (c - 2) / 8] |= (byte)(1 << (int)((c - 2) % 8));
        public void Put(long offset, byte[] data) => data.CopyTo(D, offset);

        public static byte[] Bitmap()
        {
            var e = new byte[32];
            e[0] = 0x81;
            BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(20), 2);
            BinaryPrimitives.WriteUInt64LittleEndian(e.AsSpan(24), (Clusters + 7) / 8);
            return e;
        }
    }

    private static byte[] ExEntry(string name, bool dir, uint cluster, long size, bool noChain, bool deleted)
    {
        int nameEntries = (name.Length + 14) / 15;
        var set = new byte[32 * (2 + nameEntries)];
        set[0] = deleted ? (byte)0x05 : (byte)0x85;
        set[1] = (byte)(1 + nameEntries);
        BinaryPrimitives.WriteUInt16LittleEndian(set.AsSpan(4), (ushort)(dir ? 0x10 : 0x20));
        BinaryPrimitives.WriteUInt32LittleEndian(set.AsSpan(12), (uint)(((2024 - 1980) << 9 | 7 << 5 | 15) << 16 | (10 << 11 | 30 << 5)));
        set[32] = deleted ? (byte)0x40 : (byte)0xC0;
        set[33] = (byte)(1 | (noChain ? 2 : 0));
        set[35] = (byte)name.Length;
        BinaryPrimitives.WriteInt64LittleEndian(set.AsSpan(40), size);
        BinaryPrimitives.WriteUInt32LittleEndian(set.AsSpan(52), cluster);
        BinaryPrimitives.WriteInt64LittleEndian(set.AsSpan(56), size);
        for (int k = 0; k < nameEntries; k++)
        {
            int at = 64 + 32 * k;
            set[at] = deleted ? (byte)0x41 : (byte)0xC1;
            for (int c = 0; c < 15 && k * 15 + c < name.Length; c++) BinaryPrimitives.WriteUInt16LittleEndian(set.AsSpan(at + 2 + c * 2), name[k * 15 + c]);
        }
        return set;
    }

    [Fact]
    public void ExFat_does_not_rate_guesses_as_good()
    {
        var img = new ExFatImage();
        // Kette 10 → 11 → abgerissen: die Lage der Datei ist nur noch geraten
        img.SetFat(10, 0);
        img.SetFat(4, 0xFFFFFFFF);
        img.Put(img.Cl(4), [.. ExFatImage.Bitmap(), .. ExEntry("rest.dat", false, 10, 1000, false, true), .. ExEntry("ganz.dat", false, 20, 1000, true, true)]);
        var found = ScanAll(new MemoryDevice(img.D), ExFatScanner.Scan).ToDictionary(f => f.Name, f => f.Chance);
        Assert.Equal((Chance.Unknown, Chance.Good), (found["rest.dat"], found["ganz.dat"]));

        var bad = new BadDevice(img.D, new Extent(img.Cl(2), 512));
        Assert.Null(ExFatScanner.FreeRanges(bad));
        Assert.All(ScanAll(bad, ExFatScanner.Scan), f => Assert.Equal(Chance.Unknown, f.Chance));
    }

    [Fact]
    public void ExFat_finds_deleted_files_with_names_folders_chains_and_chance()
    {
        var img = new ExFatImage();
        var photo = Pattern(700, 3);
        var letter = Encoding.ASCII.GetBytes("Liebe Oma, danke!!!!");
        var frag = Pattern(1000, 5);
        img.Put(img.Cl(10), photo);
        img.Put(img.Cl(20), ExEntry("Brief an Oma.txt", false, 21, 20, true, true));
        img.Put(img.Cl(21), letter);
        img.Put(img.Cl(30), Pattern(1024, 9));
        img.Use(30); // überschrieben
        img.Put(img.Cl(40), "hallo"u8.ToArray());
        img.Use(40);
        img.SetFat(40, 0xFFFFFFFF);
        // zersplittert über die FAT-Kette: 50 → 52 (Windows lässt die Kette beim Löschen stehen)
        img.Put(img.Cl(50), frag[..512]);
        img.Put(img.Cl(52), frag[512..]);
        img.SetFat(50, 52);
        img.SetFat(52, 0xFFFFFFFF);
        img.SetFat(4, 5); // Wurzel braucht zwei Cluster
        img.SetFat(5, 0xFFFFFFFF);
        img.Use(5);
        img.Put(img.Cl(4), [.. ExFatImage.Bitmap(),
            .. ExEntry("Urlaubsfoto 2024.jpg", false, 10, 700, true, true),
            .. ExEntry("Alter Ordner", true, 20, 512, true, true),
            .. ExEntry("x.bin", false, 30, 1024, true, true),
            .. ExEntry("keep.txt", false, 40, 5, false, false),
            .. ExEntry("frag.dat", false, 50, 1000, false, true)]);

        var dev = new MemoryDevice(img.D);
        var found = ScanAll(dev, ExFatScanner.Scan).ToDictionary(f => f.FullPath);

        Assert.Equal(["Alter Ordner\\Brief an Oma.txt", "frag.dat", "Urlaubsfoto 2024.jpg", "x.bin"], found.Keys.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(photo, ReadAll(found["Urlaubsfoto 2024.jpg"]));
        Assert.Equal(Chance.Good, found["Urlaubsfoto 2024.jpg"].Chance);
        Assert.Equal(new DateTime(2024, 7, 15, 10, 30, 0), found["Urlaubsfoto 2024.jpg"].Modified);
        Assert.Equal(letter, ReadAll(found["Alter Ordner\\Brief an Oma.txt"]));
        Assert.Equal(frag, ReadAll(found["frag.dat"]));
        Assert.Equal(Chance.Partial, found["x.bin"].Chance);

        var free = ExFatScanner.FreeRanges(dev)!;
        bool IsFree(uint c) => free.Any(r => img.Cl(c) >= r.Offset && img.Cl(c) < r.Offset + r.Length);
        Assert.False(IsFree(4));
        Assert.False(IsFree(30));
        Assert.True(IsFree(10));
        Assert.True(IsFree(31));
    }

    [SkippableTheory]
    [InlineData("fat32.vhd")]
    [InlineData("exfat.vhd")]
    public void Real_images_contain_deleted_files(string file)
    {
        var dir = Environment.GetEnvironmentVariable("GIMBO_TEST_IMAGES");
        Skip.If(string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, file)), "GIMBO_TEST_IMAGES fehlt");
        using var disk = FileDevice.Open(Path.Combine(dir!, file));
        var found = new List<FoundFile>();
        foreach (var p in Partitions.Read(disk))
        {
            var vol = disk.Slice(p.Offset, p.Length);
            switch (Partitions.Detect(vol))
            {
                case FsType.ExFat: ExFatScanner.Scan(vol, new ScanContext(found.Add)); Assert.NotNull(ExFatScanner.FreeRanges(vol)); break;
                case FsType.Fat12 or FsType.Fat16 or FsType.Fat32: FatScanner.Scan(vol, new ScanContext(found.Add)); Assert.NotNull(FatScanner.FreeRanges(vol)); break;
            }
        }
        Assert.NotEmpty(found);
        foreach (var f in found.Where(f => f.Size < 1 << 20)) Assert.Equal(f.Size, ReadAll(f).Length);
    }
}
