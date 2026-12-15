using System.Buffers.Binary;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;

namespace GimboCovery.Core.Tests;

public class CoreTests
{
    [Fact]
    public void ExtentStream_ReadsPiecesHolesAndPadsToSize()
    {
        var data = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();
        var dev = new MemoryDevice(data);
        using var s = dev.Open([new Extent(10, 5), new Extent(-1, 3), new Extent(50, 2)], 12);
        var got = new byte[20];
        int n = s.Read(got, 0, 20);
        Assert.Equal(12, n);
        Assert.Equal(new byte[] { 10, 11, 12, 13, 14, 0, 0, 0, 50, 51, 0, 0 }, got[..12]);
    }

    [Fact]
    public void Partitions_ReadMbrAndDetectFat32()
    {
        var disk = new byte[2 * 1024 * 1024];
        disk[510] = 0x55;
        disk[511] = 0xAA;
        var e = disk.AsSpan(446);
        e[4] = 0x0C;
        BinaryPrimitives.WriteUInt32LittleEndian(e[8..], 2048);
        BinaryPrimitives.WriteUInt32LittleEndian(e[12..], 1024);
        var boot = disk.AsSpan(2048 * 512);
        BinaryPrimitives.WriteUInt16LittleEndian(boot[11..], 512);
        boot[13] = 1;
        "FAT32   "u8.CopyTo(boot[82..]);
        boot[510] = 0x55;
        boot[511] = 0xAA;
        var parts = Partitions.Read(new MemoryDevice(disk));
        var p = Assert.Single(parts);
        Assert.Equal(2048L * 512, p.Offset);
        Assert.Equal(FsType.Fat32, Partitions.Detect(new MemoryDevice(disk).Slice(p.Offset, p.Length)));
    }

    [Theory]
    [InlineData(@"..\..\Windows", "evil.txt")]
    [InlineData(@"a\..\..\b", "x.txt")]
    public void Recoverer_StaysInsideTarget(string folder, string name)
    {
        var f = new FoundFile { Name = name, Folder = folder, Origin = Origin.Deleted, Open = () => Stream.Null };
        var target = Path.Combine(Path.GetTempPath(), "gimbo-ziel");
        var path = Recoverer.TargetPath(target, f);
        Assert.StartsWith(Path.GetFullPath(target) + "\\", path);
        Assert.DoesNotContain("..", path);
    }

    [Theory]
    [InlineData("CON.txt", "_CON.txt")]
    [InlineData("a:b?.jpg", "a_b_.jpg")]
    [InlineData("..", "")]
    [InlineData("name. ", "name")]
    public void Recoverer_CleansNames(string input, string expected) => Assert.Equal(expected, Recoverer.Clean(input));

    [Theory]
    [InlineData(0, 512)]
    [InlineData(700, 1000)]
    [InlineData(511, 2)]
    [InlineData(4000, 5000)] // über das Ende hinaus: nur bis dahin
    [InlineData(4999, 1)]
    public void FileDevice_ReadsAlignedLikeADrive(long offset, int count)
    {
        // Laufwerke lesen nur ganze Sektoren: krumme Stellen und das kurze Ende müssen trotzdem stimmen
        var data = new byte[5000];
        new Random(9).NextBytes(data);
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file, data);
            using var dev = FileDevice.Open(file, 512);
            var got = dev.Read(offset, count);
            Assert.Equal(data.AsSpan((int)offset, (int)Math.Min(count, data.Length - offset)).ToArray(), got);
            Assert.Equal(0, dev.BadBytes);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Recoverer_CountsShortCopyAsFailed()
    {
        var target = Path.Combine(Path.GetTempPath(), "gimbo-test-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            // Handy abgesteckt: adb liefert nichts bzw. nur einen Teil
            var r = Recoverer.Save([new FoundFile { Name = "foto.jpg", Size = 5000, Origin = Origin.Phone, Open = () => new MemoryStream(new byte[1200]) }], target);
            Assert.Equal(0, r.Saved);
            Assert.Equal(1, r.Failed);
            Assert.Empty(Directory.GetFiles(target, "*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(target)) Directory.Delete(target, true);
        }
    }

    [Fact]
    public void Recoverer_WritesUnderPartNameUntilComplete()
    {
        var target = Path.Combine(Path.GetTempPath(), "gimbo-test-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var seen = new List<string>();
            var f = new FoundFile { Name = "video.mp4", Size = 3 << 20, Origin = Origin.Deleted, Open = () => new Watch(3 << 20, () => seen.AddRange(Directory.GetFiles(target, "*", SearchOption.AllDirectories).Select(Path.GetFileName)!)) };
            var r = Recoverer.Save([f], target);
            Assert.Equal(1, r.Saved);
            // während des Kopierens nur die .part-Datei, danach nur der richtige Name
            Assert.All(seen, n => Assert.Equal("video.mp4.part", n));
            Assert.NotEmpty(seen);
            Assert.Equal(["video.mp4"], Directory.GetFiles(target, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(target, true);
        }
    }

    /// <summary>Datenstrom, der vor jedem Lesen nachsieht, was im Ziel liegt.</summary>
    private sealed class Watch(int size, Action look) : MemoryStream(new byte[size])
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            look();
            return base.Read(buffer, offset, count);
        }
    }

    [Fact]
    public void Recoverer_SavesWithoutOverwriting()
    {
        var target = Path.Combine(Path.GetTempPath(), "gimbo-test-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            FoundFile F(string text) => new() { Name = "a.txt", Folder = "x", Origin = Origin.Deleted, Open = () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)) };
            var r = Recoverer.Save([F("eins"), F("zwei")], target);
            Assert.Equal(2, r.Saved);
            var dir = Path.Combine(target, Recoverer.OriginFolder(F("")), "x");
            Assert.Equal("eins", File.ReadAllText(Path.Combine(dir, "a.txt")));
            Assert.Equal("zwei", File.ReadAllText(Path.Combine(dir, "a (2).txt")));
        }
        finally
        {
            Directory.Delete(target, true);
        }
    }
}
