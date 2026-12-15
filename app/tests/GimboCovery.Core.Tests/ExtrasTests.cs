using System.Text;
using GimboCovery.Core.Android;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Windows;

namespace GimboCovery.Core.Tests;

public class ExtrasTests
{
    private static readonly DateTime When = new(2026, 12, 1, 10, 30, 0, DateTimeKind.Local);

    private static byte[] InfoV1(string path, long size)
    {
        var b = new byte[24 + 520];
        BitConverter.GetBytes(1L).CopyTo(b, 0);
        BitConverter.GetBytes(size).CopyTo(b, 8);
        BitConverter.GetBytes(When.ToFileTime()).CopyTo(b, 16);
        Encoding.Unicode.GetBytes(path).CopyTo(b, 24);
        return b;
    }

    private static byte[] InfoV2(string path, long size)
    {
        var name = Encoding.Unicode.GetBytes(path + "\0");
        var b = new byte[28 + name.Length];
        BitConverter.GetBytes(2L).CopyTo(b, 0);
        BitConverter.GetBytes(size).CopyTo(b, 8);
        BitConverter.GetBytes(When.ToFileTime()).CopyTo(b, 16);
        BitConverter.GetBytes(path.Length + 1).CopyTo(b, 24);
        name.CopyTo(b, 28);
        return b;
    }

    [Fact]
    public void RecycleInfo_v1_and_v2()
    {
        var a = RecycleBin.Parse(InfoV1(@"C:\Users\Ä b\Bild.jpg", 1234))!;
        Assert.Equal(@"C:\Users\Ä b\Bild.jpg", a.OriginalPath);
        Assert.Equal(1234, a.Size);
        Assert.Equal(When, a.Deleted);
        var b = RecycleBin.Parse(InfoV2(@"D:\Daten\x.txt", 5))!;
        Assert.Equal(@"D:\Daten\x.txt", b.OriginalPath);
        Assert.Null(RecycleBin.Parse(new byte[30]));
        Assert.Null(RecycleBin.Parse(new byte[10]));
    }

    [Fact]
    public void RecycleBin_files_and_folders()
    {
        var dir = Path.Combine(Path.GetTempPath(), "covery-rb-" + Guid.NewGuid().ToString("N")[..6]);
        var sid = Path.Combine(dir, "$Recycle.Bin", "S-1-5-21-1");
        Directory.CreateDirectory(sid);
        try
        {
            File.WriteAllBytes(Path.Combine(sid, "$IABC123.txt"), InfoV2(@"C:\Users\x\Doku\Brief.txt", 3));
            File.WriteAllText(Path.Combine(sid, "$RABC123.txt"), "abc");
            File.WriteAllBytes(Path.Combine(sid, "$IDEF456"), InfoV2(@"C:\Users\x\Urlaub", 0));
            Directory.CreateDirectory(Path.Combine(sid, "$RDEF456", "Tag 1"));
            File.WriteAllText(Path.Combine(sid, "$RDEF456", "Tag 1", "a.jpg"), "jpg");
            File.WriteAllBytes(Path.Combine(sid, "$IGONE"), InfoV2(@"C:\weg.txt", 1)); // ohne $R: kein Fund

            var found = new List<FoundFile>();
            RecycleBin.ScanFolder(Path.Combine(dir, "$Recycle.Bin"), new ScanContext(found.Add));

            Assert.Equal(2, found.Count);
            var brief = found.Single(f => f.Name == "Brief.txt");
            Assert.Equal(@"Users\x\Doku", brief.Folder);
            Assert.Equal(When, brief.Deleted);
            Assert.Equal(Origin.RecycleBin, brief.Origin);
            using (var s = new StreamReader(brief.Open())) Assert.Equal("abc", s.ReadToEnd());
            var jpg = found.Single(f => f.Name == "a.jpg");
            Assert.Equal(@"Users\x\Urlaub\Tag 1", jpg.Folder);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Imager_copies_everything()
    {
        var data = new byte[(9 << 20) + 777];
        new Random(4).NextBytes(data);
        var file = Path.GetTempFileName();
        try
        {
            var r = Imager.Copy(new MemoryDevice(data), file, null, default);
            Assert.Equal(data.Length, r.Bytes);
            Assert.Equal(0, r.BadBytes);
            Assert.Equal(data, File.ReadAllBytes(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Adb_devices()
    {
        var d = Adb.ParseDevices("* daemon started successfully\nList of devices attached\n" +
            "R58M12ABC\tdevice product:a52q model:SM_A525F device:a52q transport_id:1\r\n" +
            "192.168.1.5:41235  unauthorized transport_id:2\n\n");
        Assert.Equal(2, d.Count);
        Assert.Equal(new PhoneDevice("R58M12ABC", "device", "SM A525F"), d[0]);
        Assert.True(d[0].Ready);
        Assert.False(d[1].Ready);
        Assert.Equal("", d[1].Model);
    }

    [Fact]
    public void Adb_find_lines()
    {
        var out_ = "1200|1764000000|/sdcard/DCIM/Camera/.trashed-1766592000-IMG 2026 Ä.jpg\n"
                 + "50|1764000000|/sdcard/DCIM/.thumbnails/123.jpg\r\n"
                 + "99|1764000000|/sdcard/Android/media/com.whatsapp/WhatsApp/Media/WhatsApp Images/a|b.jpg\n"
                 + "7|1764000000|/storage/1A2B-3C4D/Android/.Trash/com.sec.android.gallery3d/x.mp4\n"
                 + "kaputt\n";
        var paths = new List<string>();
        var f = Adb.ParseFind(out_, p => { paths.Add(p); return () => Stream.Null; });
        Assert.Equal(4, f.Count);
        Assert.Equal("IMG 2026 Ä.jpg", f[0].Name);
        Assert.Equal(@"DCIM\Camera", f[0].Folder);
        Assert.Equal(1200, f[0].Size);
        Assert.Contains("2025", f[0].Note);
        Assert.Equal("123.jpg", f[1].Name);
        Assert.Equal("a|b.jpg", f[2].Name);
        Assert.Equal("WhatsApp", f[2].Note);
        Assert.EndsWith(@"Android\.Trash\com.sec.android.gallery3d", f[3].Folder);
        Assert.Equal("/sdcard/Android/media/com.whatsapp/WhatsApp/Media/WhatsApp Images/a|b.jpg", paths[2]);
        Assert.All(f, x => Assert.Equal(Origin.Phone, x.Origin));
    }

    [Fact]
    public void Adb_trashed_and_quote()
    {
        Assert.Equal(("a-b.jpg", (DateTime?)DateTimeOffset.FromUnixTimeSeconds(1766592000).LocalDateTime), Adb.Trashed(".trashed-1766592000-a-b.jpg"));
        Assert.Equal(("x.jpg", (DateTime?)null), Adb.Trashed(".trashed-x.jpg"));
        Assert.Null(Adb.Trashed("x.jpg"));
        Assert.Equal("'/sdcard/it'\\''s ok.jpg'", Adb.Quote("/sdcard/it's ok.jpg"));
    }

    [Fact]
    public void Shadow_skips_caches()
    {
        Assert.True(ShadowScan.Skip("Temp"));
        Assert.True(ShadowScan.Skip("Code Cache"));
        Assert.True(ShadowScan.Skip("INetCache"));
        Assert.True(ShadowScan.Skip("AppData"));
        Assert.False(ShadowScan.Skip("Dokumente"));
    }

    [Fact]
    public void Shadow_finds_older_version_behind_a_newer_unchanged_copy()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "gimbo-shadow-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            string Put(string top, string rel, string text)
            {
                var p = Path.Combine(tmp, top, "Users", rel);
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                File.WriteAllText(p, text);
                File.SetLastWriteTimeUtc(p, When.ToUniversalTime());
                return p;
            }
            Put("live", "Excel.xlsx", "kaputt");
            Put("neu", "Excel.xlsx", "kaputt");                 // neueste Kopie: schon die kaputte Fassung
            Put("alt", "Excel.xlsx", "die gute Fassung");      // ältere Kopie: die gesuchte
            Put("alt", @"AppData\Local\x.db", "Programmdaten");
            var found = new List<FoundFile>();
            ShadowScan.Scan(Path.Combine(tmp, "live"),
                [new Snapshot(Path.Combine(tmp, "neu"), When.AddDays(-1)), new Snapshot(Path.Combine(tmp, "alt"), When.AddDays(-7))],
                new ScanContext(found.Add), "Users");
            var f = Assert.Single(found);
            using var r = new StreamReader(f.Open());
            Assert.Equal("die gute Fassung", r.ReadToEnd());
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }
}
