using System.Diagnostics;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Windows;

namespace GimboCovery.Core.Tests;

/// <summary>Gerät mit unlesbaren Bereichen: liest dort Nullen und zählt sie.</summary>
internal sealed class BadDevice(byte[] data, params Extent[] bad) : BlockDevice
{
    public override long Length => data.Length;

    public override int ReadAt(long offset, Span<byte> dest)
    {
        if (offset < 0 || offset >= data.Length) return 0;
        int n = (int)Math.Min(dest.Length, data.Length - offset);
        data.AsSpan((int)offset, n).CopyTo(dest);
        foreach (var b in bad)
        {
            long from = Math.Max(b.Offset, offset), to = Math.Min(b.Offset + b.Length, offset + n);
            if (from >= to) continue;
            dest[(int)(from - offset)..(int)(to - offset)].Clear();
            AddBad(to - from);
        }
        return n;
    }
}

public sealed class DiskTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("gimbo-disk-").FullName;

    public void Dispose()
    {
        // Verknüpfungen zuerst und einzeln, sonst will .NET sie als Laufwerk aushängen
        foreach (var d in new DirectoryInfo(_dir).GetDirectories("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Where(d => d.LinkTarget is not null)) d.Delete();
        Directory.Delete(_dir, true);
    }

    private static void Run(string exe, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    private static FoundFile File_(string name, string text, string folder = "") =>
        new() { Name = name, Folder = folder, Origin = Origin.Deleted, Open = () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)) };

    [Fact]
    public void SourceDiskIsRecognizedBehindSubstAndLinks()
    {
        var own = Drives.List().Select(d => d.Number).Where(n => Drives.IsOn(_dir, [n]) == true).ToArray();
        Assert.NotEmpty(own);
        Assert.True(Drives.IsOn(Path.Combine(_dir, "gibt", "es", "noch nicht.img"), own));
        Assert.False(Drives.IsOn(_dir, [999]));

        var link = Path.Combine(_dir, "link");
        Run("cmd.exe", "/c", "mklink", "/J", link, Directory.CreateDirectory(Path.Combine(_dir, "ziel")).FullName);
        Assert.True(Drives.IsOn(link, own));

        char letter = Enumerable.Range('G', 'Z' - 'G' + 1).Select(c => (char)c).Last(c => !Directory.Exists(c + @":\") && !DriveInfo.GetDrives().Any(d => d.Name[0] == c));
        Run("subst.exe", letter + ":", _dir);
        try
        {
            Assert.True(Drives.IsOn(letter + @":\", own));
            Assert.True(Drives.IsOn(letter + @":\neu\x.img", own));
        }
        finally
        {
            Run("subst.exe", letter + ":", "/D");
        }
    }

    [Fact]
    public void UnknownTargetIsNotTakenAsSafe() => Assert.Null(Drives.IsOn(@"\\localhost\gibtesnicht$\x", [0]));

    [Fact]
    public void DisksHaveASizeAndFreeSpaceIsKnown()
    {
        Assert.Contains(Drives.List(), d => d.Size > 1L << 30);
        Assert.True(Drives.FreeSpace(_dir) > 0);
        Assert.Null(Drives.FreeSpace(@"\\localhost\gibtesnicht$"));
    }

    [Fact]
    public void UnreadableAreaIsCountedAndCanBeCancelled()
    {
        var file = Path.Combine(_dir, "defekt.img");
        File.WriteAllBytes(file, Enumerable.Repeat((byte)7, 1 << 20).ToArray());
        using var holder = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        holder.Lock(4096, 1024); // gesperrte Bytes meldet Windows beim Lesen wie einen Fehler
        using var dev = FileDevice.Open(file);
        var b = dev.Read(0, 1 << 16);
        Assert.Equal((1024L, (byte)7, (byte)0), (dev.BadBytes, b[4095], b[4096]));
        dev.Cancel = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => dev.Read(0, 1 << 16));
        dev.Cancel = default;
        Assert.Equal(1 << 16, dev.Read(0, 1 << 16).Length);
    }

    [Theory]
    [InlineData(21, true)]
    [InlineData(1006, true)]
    [InlineData(1112, true)]
    [InlineData(1617, true)]
    [InlineData(23, false)]
    [InlineData(1117, false)]
    public void RemovedDriveIsNotABadSector(int code, bool gone) => Assert.Equal(gone, FileDevice.Gone(new IOException("", unchecked((int)0x80070000 | code))));

    [Fact]
    public void MbrOfA4096ByteDiskUsesItsSectors()
    {
        var d = new byte[1 << 20];
        d[446 + 4] = 7;
        BitConverter.GetBytes(16).CopyTo(d, 446 + 8);
        BitConverter.GetBytes(100).CopyTo(d, 446 + 12);
        (d[510], d[511]) = (0x55, 0xAA);
        var p = Assert.Single(Partitions.Read(new MemoryDevice(d), 4096));
        Assert.Equal((65536L, 409600L), (p.Offset, p.Length));
    }

    [Fact]
    public void OwnShareNeedsAQuestion()
    {
        // Verwaltungsfreigabe, nur mit Adminrechten erreichbar
        var share = @"\\localhost\" + Path.GetTempPath()[0] + "$";
        if (Directory.Exists(share)) Assert.Null(Drives.IsOn(share, [0]));
    }

    [Fact]
    public void ReadingBesideDoesNotDamageAFile()
    {
        var dev = new BadDevice(new byte[8192], new Extent(4096, 512));
        using var good = new ExtentStream(new Beside(dev), [new Extent(0, 4096)], 4096);
        good.ReadExactly(new byte[4096]);
        Assert.Equal((0, 512), (good.BadBytes, dev.BadBytes));
    }

    /// <summary>Während gelesen wird, trifft ein anderer Thread auf die defekte Stelle.</summary>
    private sealed class Beside(BadDevice dev) : BlockDevice
    {
        public override long Length => dev.Length;
        public override long BadBytes => dev.BadBytes;
        public override int ReadAt(long offset, Span<byte> dest)
        {
            var other = new Thread(() => dev.ReadAt(4096, new byte[512]));
            other.Start();
            other.Join();
            return dev.ReadAt(offset, dest);
        }
    }

    [Fact]
    public void DamagedFileIsReported()
    {
        var dev = new BadDevice(Enumerable.Repeat((byte)1, 8192).ToArray(), new Extent(4096, 512));
        FoundFile At(string name, long offset) => new() { Name = name, Size = 4096, Origin = Origin.Deleted, Open = () => dev.Open([new Extent(offset, 4096)], 4096) };
        var r = Recoverer.Save([At("heil.bin", 0), At("defekt.bin", 4096)], _dir);
        Assert.Equal((2, 0, 1), (r.Saved, r.Failed, r.Damaged));
        Assert.Contains("defekt.bin", Assert.Single(r.Errors));
    }

    [Fact]
    public void PartFilesAreNotOverwritten()
    {
        var r = Recoverer.Save([File_("film.mp4.part", "eins"), File_("film.mp4", "zwei"), File_("film.mp4.part", "drei")], _dir);
        Assert.Equal(3, r.Saved);
        var texts = Directory.GetFiles(_dir, "*", SearchOption.AllDirectories).Select(File.ReadAllText).Order();
        Assert.Equal(["drei", "eins", "zwei"], texts);
    }

    [Fact]
    public void LongNamesKeepTheirExtension()
    {
        var name = Path.GetFileName(Recoverer.TargetPath(_dir, File_(new string('a', 220) + ".docx", "")));
        Assert.EndsWith("a.docx", name);
        Assert.InRange(name.Length, 100, 200);
    }

    [Fact]
    public void LinkOutOfTheTargetIsRefused()
    {
        var target = Directory.CreateDirectory(Path.Combine(_dir, "ziel")).FullName;
        var outside = Directory.CreateDirectory(Path.Combine(_dir, "fremd")).FullName;
        var f = File_("x.dll", "böse");
        Run("cmd.exe", "/c", "mklink", "/J", Path.Combine(target, Recoverer.OriginFolder(f)), outside);
        var r = Recoverer.Save([f], target);
        Assert.Equal((0, 1), (r.Saved, r.Failed));
        Assert.Empty(Directory.GetFiles(outside));
        // der gewählte Ordner selbst darf eine Verknüpfung sein
        var link = Path.Combine(_dir, "wahl");
        Run("cmd.exe", "/c", "mklink", "/J", link, Directory.CreateDirectory(Path.Combine(_dir, "echt")).FullName);
        Assert.Equal(1, Recoverer.Save([f], link).Saved);
    }

    [Fact]
    public void SettingsAreNotWrittenThroughALink()
    {
        var outside = Directory.CreateDirectory(Path.Combine(_dir, "fremd")).FullName;
        var link = Path.Combine(_dir, "GimboCovery");
        Run("cmd.exe", "/c", "mklink", "/J", link, outside);
        File.WriteAllText(Path.Combine(outside, "settings.wiederherstellen.json"), "{}");
        var store = new Settings.SettingsStore(link);
        Assert.NotNull(store.Load());
        Assert.False(store.TrySave(new Settings.AppSettings()));
        Assert.NotEmpty(store.LastSaveError!);
        Assert.Equal(["settings.wiederherstellen.json"], Directory.GetFiles(outside).Select(Path.GetFileName));
    }

    private sealed class StallingStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (Position > 0) await Task.Delay(Timeout.Infinite, ct);
            Position = 10;
            return 10;
        }
    }

    [Fact]
    public async Task SilentConnectionEndsTheDownload()
    {
        var dst = new MemoryStream();
        var copy = Util.Download.CopyAsync(new StallingStream(), dst, null, default, TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAsync<IOException>(() => copy.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(10, dst.Length);
        using var cts = new CancellationTokenSource(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Util.Download.CopyAsync(new StallingStream(), dst, null, cts.Token));
    }

    [Theory]
    [InlineData("12|1700000000|/sdcard/a.jpg\nGIMBO-ENDE\r\n", true)]
    [InlineData("GIMBO-ENDE\n", true)]
    [InlineData("12|1700000000|/sdcard/a.jpg\n", false)]
    [InlineData("", false)]
    public void BrokenPhoneConnectionIsNoticed(string output, bool whole) => Assert.Equal(whole, Android.Adb.IsWhole(output));

    [Fact]
    public void ShadowCopyWithoutUsersFolderIsSearchedWhole()
    {
        var old = Directory.CreateDirectory(Path.Combine(_dir, "alt", "Fotos")).FullName;
        File.WriteAllText(Path.Combine(old, "a.jpg"), "bild");
        Directory.CreateDirectory(Path.Combine(_dir, "live"));
        var found = new List<FoundFile>();
        ShadowScan.Scan(Path.Combine(_dir, "live"), [new Snapshot(Path.Combine(_dir, "weg"), DateTime.Now), new Snapshot(Path.Combine(_dir, "alt"), DateTime.Now)], new ScanContext(found.Add), "Users");
        var f = Assert.Single(found);
        Assert.Equal(@"Fotos\a.jpg", f.FullPath);
    }
}
