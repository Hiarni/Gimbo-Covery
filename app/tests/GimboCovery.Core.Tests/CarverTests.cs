using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using GimboCovery.Core.Carve;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using Xunit.Abstractions;

namespace GimboCovery.Core.Tests;

public class CarverTests(ITestOutputHelper output)
{
    private sealed record Placed(long Offset, byte[] Data, string Ext, Chance Chance, DateTime? Modified = null);

    private static readonly DateTime JpegDate = new(2023, 5, 17, 14, 30, 0);
    private static readonly DateTime TiffDate = new(2021, 3, 4, 5, 6, 7);
    private static readonly DateTime Mp4Date = new DateTime(2022, 1, 2, 3, 4, 5, DateTimeKind.Utc).ToLocalTime();

    /// <summary>Müll mit echten Dateien an Sektorgrenzen, am Ende ein abgeschnittenes JPEG.</summary>
    private static (MemoryDevice Dev, List<Placed> Files) Build()
    {
        var r = new Random(42);
        var files = new List<(byte[] Data, string Ext, DateTime? Mod)>
        {
            (Jpeg(r, 4000, withThumb: true), "jpg", JpegDate),
            (Png(r), "png", null),
            (Gif(r), "gif", null),
            (Bmp(r), "bmp", null),
            (Dng(r), "dng", TiffDate),
            (Mp4(r), "mp4", Mp4Date),
            (Heic(r), "heic", null),
            (Wav(r), "wav", null),
            (Mkv(r), "mkv", null),
            (Mp3(r), "mp3", null),
            (Flac(r), "flac", null),
            (Ogg(r), "opus", null),
            (Pdf(), "pdf", null),
            (Docx(r), "docx", null),
            (ZipWithDescriptor(r), "zip", null),
            (Rar5(r), "rar", null),
            (SevenZip(r), "7z", null),
            (Psd(r), "psd", null),
            (Sqlite(r), "db", null),
            (Midi(r), "mid", null),
            (Asf(r), "wmv", null),
            (Ts(r), "ts", null),
            (Doc(r), "doc", null),
        };
        var placed = new List<Placed>();
        long pos = 4096;
        foreach (var (data, ext, mod) in files)
        {
            placed.Add(new Placed(pos, data, ext, Chance.Good, mod));
            pos = (pos + data.Length + 511) / 512 * 512 + 1024;
        }
        var cut = Jpeg(r, 30000, withThumb: false);
        int keep = 20000;
        var bytes = new byte[pos + keep];
        r.NextBytes(bytes);
        foreach (var p in placed) p.Data.CopyTo(bytes, p.Offset);
        cut.AsSpan(0, keep).CopyTo(bytes.AsSpan((int)pos));
        placed.Add(new Placed(pos, cut[..keep], "jpg", Chance.Partial));
        return (new MemoryDevice(bytes), placed);
    }

    private static List<FoundFile> Scan(BlockDevice dev, IReadOnlyList<Extent>? ranges = null)
    {
        var found = new List<FoundFile>();
        Carver.Scan(dev, new ScanContext(found.Add), ranges);
        return found;
    }

    private static byte[] Content(FoundFile f)
    {
        using var s = f.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    [Fact]
    public void FindsEveryFormatWithExactLengthAndContent()
    {
        var (dev, files) = Build();
        var found = Scan(dev);
        Assert.Equal(files.Select(f => f.Ext), found.Select(f => f.Extension));
        for (int i = 0; i < files.Count; i++)
        {
            Assert.True(files[i].Data.Length == found[i].Size, $"{files[i].Ext}: {found[i].Size} statt {files[i].Data.Length}");
            Assert.True(files[i].Data.AsSpan().SequenceEqual(Content(found[i])), files[i].Ext);
            Assert.True(files[i].Chance == found[i].Chance, $"{files[i].Ext}: {found[i].Chance}");
            if (files[i].Modified is { } m) Assert.Equal(m, found[i].Modified);
            Assert.Equal(Origin.DeepScan, found[i].Origin);
            Assert.Equal("", found[i].Folder);
        }
        Assert.Matches(@"^\w+_000001\.jpg$", found[0].Name);
    }

    [Fact]
    public void RangesLimitTheSearch()
    {
        var (dev, files) = Build();
        var png = files.First(f => f.Ext == "png");
        var gif = files.First(f => f.Ext == "gif");
        var found = Scan(dev, [new Extent(png.Offset - 512, 2048), new Extent(gif.Offset, 512)]);
        Assert.Equal(["png", "gif"], found.Select(f => f.Extension));
    }

    [Fact]
    public void VideoOfUnknownLengthDoesNotHideWhatFollows()
    {
        // abgebrochene Aufnahme: mdat mit Größe 0 („bis zum Dateiende“), dahinter ein Foto
        var r = new Random(5);
        var bytes = new byte[1 << 20];
        r.NextBytes(bytes);
        var mp4 = new List<byte>();
        Box(mp4, "ftyp", [.. "isom"u8, 0, 0, 2, 0, .. "isommp41"u8]);
        U32(mp4, 0);
        mp4.AddRange("mdat"u8.ToArray());
        mp4.CopyTo(bytes, 0);
        var png = Png(r);
        png.CopyTo(bytes, 512 * 600);
        var found = Scan(new MemoryDevice(bytes));
        Assert.Equal(["mp4", "png"], found.Select(f => f.Extension));
        Assert.Equal(png.Length, found[1].Size);
    }

    [Fact]
    public void EmbeddedPreviewIsNotASecondFind()
    {
        var (dev, files) = Build();
        var jpg = files[0];
        int thumb = jpg.Data.AsSpan(3).IndexOf(new byte[] { 0xFF, 0xD8, 0xFF }) + 3;
        Assert.Equal(0, (jpg.Offset + thumb) % 512);
        // für sich allein wäre das Vorschaubild ein gültiger Fund …
        Assert.Equal(["jpg"], Scan(dev, [new Extent(jpg.Offset + thumb, 4096)]).Select(f => f.Extension));
        // … im ganzen Foto aber nicht
        Assert.Single(Scan(dev, [new Extent(jpg.Offset, jpg.Data.Length)]));
    }

    [Fact]
    public void FileAcrossReadBlocksThenNextFile()
    {
        var r = new Random(3);
        var bytes = new byte[12 << 20];
        r.NextBytes(bytes);
        var wav = new List<byte>();
        wav.AddRange("RIFF"u8.ToArray());
        U32(wav, 4 + 8 + (6 << 20), true);
        wav.AddRange("WAVEdata"u8.ToArray());
        U32(wav, 6 << 20, true);
        wav.AddRange(Rnd(r, 6 << 20));
        wav.CopyTo(bytes, 4096);
        var png = Png(r);
        long pngAt = (4096 + wav.Count + 511) / 512 * 512 + 512;
        png.CopyTo(bytes, pngAt);
        var found = Scan(new MemoryDevice(bytes));
        Assert.Equal(["wav", "png"], found.Select(f => f.Extension));
        Assert.Equal(wav.Count, found[0].Size);
    }

    [Fact]
    public void TinyPicturesAreIgnored()
    {
        var bytes = new byte[64 * 1024];
        var r = new Random(1);
        r.NextBytes(bytes);
        Jpeg(r, 300, withThumb: false).CopyTo(bytes, 8192);
        Assert.Empty(Scan(new MemoryDevice(bytes)));
    }

    [Fact]
    public void RandomDataIsFastAndEmpty()
    {
        var bytes = new byte[256 << 20];
        new Random(7).NextBytes(bytes);
        var sw = Stopwatch.StartNew();
        var found = Scan(new MemoryDevice(bytes));
        sw.Stop();
        output.WriteLine($"256 MB in {sw.Elapsed.TotalSeconds:0.00} s");
        Assert.Empty(found);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), sw.Elapsed.ToString());
    }

    // ---------- Testdateien ----------

    private static void U16(List<byte> b, int v, bool le = false)
    {
        var x = new byte[2];
        if (le) BinaryPrimitives.WriteUInt16LittleEndian(x, (ushort)v);
        else BinaryPrimitives.WriteUInt16BigEndian(x, (ushort)v);
        b.AddRange(x);
    }

    private static void U32(List<byte> b, long v, bool le = false)
    {
        var x = new byte[4];
        if (le) BinaryPrimitives.WriteUInt32LittleEndian(x, (uint)v);
        else BinaryPrimitives.WriteUInt32BigEndian(x, (uint)v);
        b.AddRange(x);
    }

    private static void U64(List<byte> b, long v, bool le = false)
    {
        var x = new byte[8];
        if (le) BinaryPrimitives.WriteUInt64LittleEndian(x, (ulong)v);
        else BinaryPrimitives.WriteUInt64BigEndian(x, (ulong)v);
        b.AddRange(x);
    }

    private static byte[] Rnd(Random r, int n)
    {
        var b = new byte[n];
        r.NextBytes(b);
        return b;
    }

    private static void Seg(List<byte> b, int marker, byte[] data)
    {
        b.Add(0xFF);
        b.Add((byte)marker);
        U16(b, data.Length + 2);
        b.AddRange(data);
    }

    private static void Entropy(List<byte> b, Random r, int n)
    {
        for (int i = 0; i < n; i++)
        {
            byte x = (byte)r.Next(256);
            b.Add(x);
            if (x == 0xFF) b.Add(0);
            if (i == n / 2)
            {
                b.Add(0xFF);
                b.Add(0xD0);
            }
        }
    }

    private static byte[] Jpeg(Random r, int entropy, bool withThumb)
    {
        var b = new List<byte> { 0xFF, 0xD8 };
        Seg(b, 0xE0, [.. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        if (withThumb)
        {
            // Exif mit Datum und einem Vorschau-JPEG, das genau an einer Sektorgrenze der Datei beginnt
            var app = new List<byte>();
            app.AddRange("Exif\0\0"u8.ToArray());
            app.AddRange(ExifTiff());
            int thumbAt = b.Count + 4 + app.Count; // Position in der Datei ohne Füllung
            int pad = (512 - thumbAt % 512) % 512;
            app.AddRange(new byte[pad]);
            app.AddRange(Jpeg(r, 3000, withThumb: false));
            Seg(b, 0xE1, [.. app]);
        }
        Seg(b, 0xDB, Rnd(r, 65));
        Seg(b, 0xC0, Rnd(r, 15));
        Seg(b, 0xC4, Rnd(r, 30));
        Seg(b, 0xDA, Rnd(r, 10));
        Entropy(b, r, entropy);
        b.Add(0xFF);
        b.Add(0xD9);
        return [.. b];
    }

    private static byte[] ExifTiff()
    {
        var t = new List<byte>();
        t.AddRange("II*\0"u8.ToArray());
        U32(t, 8, true);
        U16(t, 1, true);
        U16(t, 0x8769, true); U16(t, 4, true); U32(t, 1, true); U32(t, 26, true);
        U32(t, 0, true);
        U16(t, 1, true);
        U16(t, 0x9003, true); U16(t, 2, true); U32(t, 20, true); U32(t, 44, true);
        U32(t, 0, true);
        t.AddRange(Encoding.ASCII.GetBytes("2023:05:17 14:30:00\0"));
        return [.. t];
    }

    private static void Chunk(List<byte> b, string type, byte[] data)
    {
        U32(b, data.Length);
        b.AddRange(Encoding.ASCII.GetBytes(type));
        b.AddRange(data);
        U32(b, 0);
    }

    private static byte[] Png(Random r)
    {
        var b = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        Chunk(b, "IHDR", [0, 0, 0, 64, 0, 0, 0, 64, 8, 2, 0, 0, 0]);
        Chunk(b, "IDAT", Rnd(r, 3000));
        Chunk(b, "IEND", []);
        return [.. b];
    }

    private static byte[] Gif(Random r)
    {
        var b = new List<byte>();
        b.AddRange("GIF89a"u8.ToArray());
        b.AddRange([16, 0, 16, 0, 0x80, 0, 0]);
        b.AddRange(Rnd(r, 6));
        b.AddRange([0x21, 0xF9, 4, 0, 0, 0, 0, 0]);
        b.AddRange([0x2C, 0, 0, 0, 0, 16, 0, 16, 0, 0, 2]);
        for (int i = 0; i < 10; i++)
        {
            b.Add(255);
            b.AddRange(Rnd(r, 255));
        }
        b.Add(0);
        b.Add(0x3B);
        return [.. b];
    }

    private static byte[] Bmp(Random r)
    {
        var b = new List<byte> { (byte)'B', (byte)'M' };
        U32(b, 6198, true); U32(b, 0, true); U32(b, 54, true);
        U32(b, 40, true); U32(b, 64, true); U32(b, 32, true); U16(b, 1, true); U16(b, 24, true);
        U32(b, 0, true); U32(b, 6144, true); U32(b, 2835, true); U32(b, 2835, true); U32(b, 0, true); U32(b, 0, true);
        b.AddRange(Rnd(r, 6144));
        return [.. b];
    }

    private static void Entry(List<byte> b, int tag, int type, long count, long value)
    {
        U16(b, tag, true); U16(b, type, true); U32(b, count, true); U32(b, value, true);
    }

    private static byte[] Dng(Random r)
    {
        var b = new List<byte>();
        b.AddRange("II*\0"u8.ToArray());
        U32(b, 8, true);
        U16(b, 5, true);
        Entry(b, 271, 2, 6, 74);
        Entry(b, 273, 4, 1, 128);
        Entry(b, 279, 4, 1, 5000);
        Entry(b, 34665, 4, 1, 80);
        U16(b, 50706, true); U16(b, 1, true); U32(b, 4, true); b.AddRange([1, 4, 0, 0]);
        U32(b, 0, true);
        b.AddRange("Canon\0"u8.ToArray());
        U16(b, 1, true);
        Entry(b, 36867, 2, 20, 98);
        U32(b, 0, true);
        b.AddRange(Encoding.ASCII.GetBytes("2021:03:04 05:06:07\0"));
        while (b.Count < 128) b.Add(0);
        b.AddRange(Rnd(r, 5000));
        return [.. b];
    }

    private static void Box(List<byte> b, string type, byte[] data)
    {
        U32(b, data.Length + 8);
        b.AddRange(Encoding.ASCII.GetBytes(type));
        b.AddRange(data);
    }

    private static byte[] Mp4(Random r)
    {
        var b = new List<byte>();
        Box(b, "ftyp", [.. "isom"u8, 0, 0, 2, 0, .. "isommp41"u8]);
        var mvhd = new List<byte> { 0, 0, 0, 0 };
        U32(mvhd, (long)(new DateTime(2022, 1, 2, 3, 4, 5, DateTimeKind.Utc) - new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds);
        mvhd.AddRange(new byte[96]);
        var moov = new List<byte>();
        Box(moov, "mvhd", [.. mvhd]);
        Box(b, "moov", [.. moov]);
        Box(b, "mdat", Rnd(r, 4000));
        return [.. b];
    }

    private static byte[] Heic(Random r)
    {
        var b = new List<byte>();
        Box(b, "ftyp", [.. "heic"u8, 0, 0, 0, 0, .. "mif1heic"u8]);
        Box(b, "meta", Rnd(r, 200));
        Box(b, "mdat", Rnd(r, 3000));
        return [.. b];
    }

    private static byte[] Wav(Random r)
    {
        var b = new List<byte>();
        b.AddRange("RIFF"u8.ToArray());
        U32(b, 4 + 24 + 8 + 3000, true);
        b.AddRange("WAVEfmt "u8.ToArray());
        U32(b, 16, true);
        b.AddRange(Rnd(r, 16));
        b.AddRange("data"u8.ToArray());
        U32(b, 3000, true);
        b.AddRange(Rnd(r, 3000));
        return [.. b];
    }

    private static byte[] Mkv(Random r)
    {
        var b = new List<byte> { 0x1A, 0x45, 0xDF, 0xA3, 0x8F, 0x42, 0x86, 0x81, 0x01, 0x42, 0x82, 0x88 };
        b.AddRange("matroska"u8.ToArray());
        b.AddRange([0x18, 0x53, 0x80, 0x67, 0x10, 0x00, 0x07, 0xD6]);
        b.AddRange([0x15, 0x49, 0xA9, 0x66, 0x47, 0xD0]);
        b.AddRange(Rnd(r, 2000));
        return [.. b];
    }

    private static byte[] Mp3(Random r)
    {
        var b = new List<byte>();
        b.AddRange("ID3"u8.ToArray());
        b.AddRange([3, 0, 0, 0, 0, 2, 0]);
        b.AddRange(new byte[256]);
        for (int i = 0; i < 30; i++)
        {
            b.AddRange([0xFF, 0xFB, 0x90, 0x00]);
            b.AddRange(Rnd(r, 413));
        }
        b.AddRange("TAG"u8.ToArray());
        b.AddRange(new byte[125]);
        return [.. b];
    }

    private static byte Crc8(IEnumerable<byte> data)
    {
        int c = 0;
        foreach (var x in data)
        {
            c ^= x;
            for (int k = 0; k < 8; k++) c = (c & 0x80) != 0 ? ((c << 1) ^ 0x07) & 0xFF : (c << 1) & 0xFF;
        }
        return (byte)c;
    }

    private static int Crc16(IEnumerable<byte> data)
    {
        int c = 0;
        foreach (var x in data)
        {
            c ^= x << 8;
            for (int k = 0; k < 8; k++) c = (c & 0x8000) != 0 ? ((c << 1) ^ 0x8005) & 0xFFFF : (c << 1) & 0xFFFF;
        }
        return c;
    }

    private static byte[] Flac(Random r)
    {
        var b = new List<byte>();
        b.AddRange("fLaC"u8.ToArray());
        b.AddRange([0x80, 0, 0, 34]);
        U16(b, 256); U16(b, 256);
        b.AddRange([0, 0, 0, 0, 0x07, 0xD0]);
        ulong packed = (44100UL << 44) | (1UL << 41) | (15UL << 36) | 1280UL;
        U64(b, (long)packed);
        b.AddRange(new byte[16]);
        for (int n = 0; n < 5; n++)
        {
            var f = new List<byte> { 0xFF, 0xF8, 0x89, 0x18, (byte)n };
            f.Add(Crc8(f));
            f.AddRange(Rnd(r, 1000));
            U16(f, Crc16(f));
            b.AddRange(f);
        }
        return [.. b];
    }

    private static void Page(List<byte> b, int type, int seq, byte[] payload)
    {
        b.AddRange("OggS"u8.ToArray());
        b.Add(0);
        b.Add((byte)type);
        U64(b, seq * 960, true);
        U32(b, 0x1234, true);
        U32(b, seq, true);
        U32(b, 0, true);
        var lacing = new List<byte>();
        for (int n = payload.Length; ; n -= 255)
        {
            lacing.Add((byte)Math.Min(n, 255));
            if (n < 255) break;
        }
        b.Add((byte)lacing.Count);
        b.AddRange(lacing);
        b.AddRange(payload);
    }

    private static byte[] Ogg(Random r)
    {
        var b = new List<byte>();
        Page(b, 2, 0, [.. "OpusHead"u8, 1, 2, 0, 0, 0x80, 0xBB, 0, 0, 0, 0, 0]);
        Page(b, 0, 1, Rnd(r, 2000));
        Page(b, 4, 2, Rnd(r, 1000));
        return [.. b];
    }

    private static byte[] Pdf()
    {
        var sb = new StringBuilder("%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n");
        for (int i = 0; i < 40; i++) sb.Append($"% Fülltext Zeile {i} für die Tiefensuche\n");
        sb.Append("xref\n0 1\n0000000000 65535 f \ntrailer\n<< >>\nstartxref\n9\n%%EOF\n");
        sb.Append("2 0 obj\n<< /Extra true >>\nendobj\n");
        for (int i = 0; i < 20; i++) sb.Append($"% Nachtrag {i}\n");
        sb.Append("startxref\n500\n%%EOF\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    private static void Local(List<byte> b, string name, byte[] data, bool descriptor)
    {
        U32(b, 0x04034B50, true); U16(b, 20, true); U16(b, descriptor ? 8 : 0, true); U16(b, 0, true); U32(b, 0, true); U32(b, 0, true);
        U32(b, descriptor ? 0 : data.Length, true); U32(b, descriptor ? 0 : data.Length, true);
        U16(b, name.Length, true); U16(b, 0, true);
        b.AddRange(Encoding.ASCII.GetBytes(name));
        b.AddRange(data);
        if (descriptor)
        {
            U32(b, 0x08074B50, true); U32(b, 0, true); U32(b, data.Length, true); U32(b, data.Length, true);
        }
    }

    private static void Central(List<byte> b, string name, int size, int offset)
    {
        U32(b, 0x02014B50, true); U16(b, 20, true); U16(b, 20, true); U16(b, 0, true); U16(b, 0, true); U32(b, 0, true); U32(b, 0, true);
        U32(b, size, true); U32(b, size, true); U16(b, name.Length, true); U16(b, 0, true); U16(b, 0, true); U16(b, 0, true); U16(b, 0, true);
        U32(b, 0, true); U32(b, offset, true);
        b.AddRange(Encoding.ASCII.GetBytes(name));
    }

    private static byte[] ZipOf(Random r, bool descriptor, params (string Name, int Size)[] entries)
    {
        var b = new List<byte>();
        var offsets = new List<int>();
        foreach (var (name, size) in entries)
        {
            offsets.Add(b.Count);
            Local(b, name, Rnd(r, size), descriptor);
        }
        int cd = b.Count;
        for (int i = 0; i < entries.Length; i++) Central(b, entries[i].Name, entries[i].Size, offsets[i]);
        int cdSize = b.Count - cd;
        U32(b, 0x06054B50, true); U16(b, 0, true); U16(b, 0, true); U16(b, entries.Length, true); U16(b, entries.Length, true);
        U32(b, cdSize, true); U32(b, cd, true); U16(b, 0, true);
        return [.. b];
    }

    private static byte[] Docx(Random r) => ZipOf(r, false, ("[Content_Types].xml", 200), ("word/document.xml", 800));

    private static byte[] ZipWithDescriptor(Random r) => ZipOf(r, true, ("a.txt", 700), ("b.txt", 300));

    private static byte[] Rar5(Random r)
    {
        var b = new List<byte>();
        b.AddRange("Rar!\x1A\x07\x01\0"u8.ToArray());
        b.AddRange([0, 0, 0, 0, 3, 1, 0, 0]);
        b.AddRange([0, 0, 0, 0, 14, 2, 2, 0xDC, 0x0B]);
        b.AddRange(new byte[10]);
        b.AddRange(Rnd(r, 1500));
        b.AddRange([0, 0, 0, 0, 3, 5, 0, 0]);
        return [.. b];
    }

    private static byte[] SevenZip(Random r)
    {
        var start = new List<byte>();
        U64(start, 2000, true);
        U64(start, 100, true);
        U32(start, 0, true);
        var b = new List<byte> { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0, 4 };
        U32(b, Carver.Crc32([.. start]), true);
        b.AddRange(start);
        b.AddRange(Rnd(r, 2100));
        return [.. b];
    }

    private static byte[] Psd(Random r)
    {
        var b = new List<byte>();
        b.AddRange("8BPS"u8.ToArray());
        U16(b, 1);
        b.AddRange(new byte[6]);
        U16(b, 3); U32(b, 20); U32(b, 20); U16(b, 8); U16(b, 3);
        U32(b, 0); U32(b, 0); U32(b, 0); U16(b, 0);
        b.AddRange(Rnd(r, 1200));
        return [.. b];
    }

    private static byte[] Sqlite(Random r)
    {
        var b = new byte[3 * 4096];
        r.NextBytes(b);
        "SQLite format 3\0"u8.CopyTo(b);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(16), 4096);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(24), 7);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(28), 3);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(92), 7);
        return b;
    }

    private static byte[] Midi(Random r)
    {
        var b = new List<byte>();
        b.AddRange("MThd"u8.ToArray());
        U32(b, 6); U16(b, 1); U16(b, 2); U16(b, 96);
        foreach (int n in new[] { 300, 400 })
        {
            b.AddRange("MTrk"u8.ToArray());
            U32(b, n);
            b.AddRange(Rnd(r, n));
        }
        return [.. b];
    }

    private static readonly byte[] AsfHeaderGuid = [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    private static byte[] Asf(Random r)
    {
        var b = new List<byte>();
        b.AddRange(AsfHeaderGuid);
        U64(b, 212, true); U32(b, 2, true); b.AddRange([1, 2]);
        b.AddRange([0xA1, 0xDC, 0xAB, 0x8C, 0x47, 0xA9, 0xCF, 0x11, 0x8E, 0xE4, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65]);
        U64(b, 104, true);
        b.AddRange(new byte[16]);
        U64(b, 3262, true);
        b.AddRange(new byte[104 - 48]);
        b.AddRange([0x91, 0x07, 0xDC, 0xB7, 0xB7, 0xA9, 0xCF, 0x11, 0x8E, 0xE6, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65]);
        U64(b, 78, true);
        b.AddRange([0xC0, 0xEF, 0x19, 0xBC, 0x4D, 0x5B, 0xCF, 0x11, 0xA8, 0xFD, 0x00, 0x80, 0x5F, 0x5C, 0x44, 0x2B]);
        b.AddRange(new byte[78 - 40]);
        b.AddRange([0x36, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C]);
        U64(b, 3050, true);
        b.AddRange(new byte[26]);
        b.AddRange(Rnd(r, 3000));
        return [.. b];
    }

    private static byte[] Ts(Random r)
    {
        var b = new List<byte>();
        for (int i = 0; i < 100; i++)
        {
            b.Add(0x47);
            b.AddRange(Rnd(r, 187));
        }
        return [.. b];
    }

    private static byte[] Doc(Random r)
    {
        var b = new byte[10 * 512];
        r.NextBytes(b.AsSpan(2 * 512));
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(b, 0);
        void W16(int at, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at), (ushort)v);
        void W32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), v);
        W16(24, 0x3E); W16(26, 3); W16(28, 0xFFFE); W16(30, 9); W16(32, 6);
        W32(44, 1); W32(48, 1); W32(56, 4096); W32(60, 0xFFFFFFFE); W32(68, 0xFFFFFFFE);
        for (int i = 0; i < 109; i++) W32(76 + i * 4, i == 0 ? 0 : 0xFFFFFFFF);
        int fat = 512;
        for (int i = 0; i < 128; i++) W32(fat + i * 4, 0xFFFFFFFF);
        W32(fat, 0xFFFFFFFD);
        W32(fat + 4, 0xFFFFFFFE);
        for (int i = 2; i < 8; i++) W32(fat + i * 4, (uint)(i + 1));
        W32(fat + 8 * 4, 0xFFFFFFFE);
        int dir = 1024;
        foreach (var (name, e) in new[] { ("Root Entry", 0), ("WordDocument", 1) })
        {
            Encoding.Unicode.GetBytes(name).CopyTo(b, dir + e * 128);
            W16(dir + e * 128 + 64, (name.Length + 1) * 2);
        }
        return b;
    }
}
