using GimboCovery.Core.Util;

namespace GimboCovery.Core.Tests;

public class SafetyTests
{
    [Fact]
    public void Runtime_folder_is_under_program_files()
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.StartsWith(pf + "\\", SafeFolder.Runtime, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Single_file_relaunches_unless_extracting_to_safe_folder()
    {
        Assert.True(SafeFolder.NeedsRelaunch(true, null));
        Assert.True(SafeFolder.NeedsRelaunch(true, Path.GetTempPath()));
        Assert.False(SafeFolder.NeedsRelaunch(true, SafeFolder.Runtime));
        Assert.False(SafeFolder.NeedsRelaunch(true, SafeFolder.Runtime.ToUpperInvariant() + "\\"));
        Assert.False(SafeFolder.NeedsRelaunch(false, null));
    }

    [Fact]
    public void Adb_never_comes_from_path()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gimbo-covery-path-" + Guid.NewGuid().ToString("N")[..6]);
        var oldPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "adb.exe"), "x");
            Environment.SetEnvironmentVariable("PATH", dir + ";" + oldPath);
            var found = Android.Adb.Find();
            Assert.True(found is null || found == Android.Adb.BundledAdb);
            Assert.StartsWith(SafeFolder.Root + "\\", Android.Adb.BundledAdb, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", oldPath);
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Downloaded_tools_need_the_right_signature()
    {
        const string signer = "Microsoft Corporation";
        var signed = typeof(object).Assembly.Location; // von Microsoft signiert
        var dir = Path.Combine(Path.GetTempPath(), "gimbo-covery-sig-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            Directory.CreateDirectory(dir);
            Assert.Throws<InvalidDataException>(() => Android.Adb.CheckTools(dir, signer)); // adb.exe fehlt
            var adb = Path.Combine(dir, "adb.exe");
            File.Copy(signed, adb);
            Android.Adb.CheckTools(dir, signer);
            Assert.Throws<InvalidDataException>(() => Android.Adb.CheckTools(dir)); // gültig, aber nicht von Google

            var dll = Path.Combine(dir, "AdbWinApi.dll");
            File.Copy(typeof(SafetyTests).Assembly.Location, dll); // ohne Signatur
            Assert.Throws<InvalidDataException>(() => Android.Adb.CheckTools(dir, signer));
            File.Delete(dll);

            var bytes = File.ReadAllBytes(adb);
            bytes[bytes.Length / 2] ^= 1;
            File.WriteAllBytes(adb, bytes);
            Assert.Throws<InvalidDataException>(() => Android.Adb.CheckTools(dir, signer));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>Echte Werkzeuge aus dem Android-SDK, wenn eines installiert ist.</summary>
    [Fact]
    public void Real_platform_tools_are_accepted()
    {
        var sdk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "platform-tools");
        if (Directory.Exists(sdk)) Android.Adb.CheckTools(sdk);
    }

    [Theory]
    [InlineData(21, true)] // nicht bereit
    [InlineData(433, true)] // Gerät existiert nicht
    [InlineData(1167, true)] // Gerät nicht angeschlossen
    [InlineData(23, false)] // CRC-Fehler: defekter Sektor
    [InlineData(1117, false)] // E/A-Gerätefehler
    public void Unplugged_drive_is_not_a_bad_sector(int win32, bool gone) =>
        Assert.Equal(gone, Disk.FileDevice.Gone(new IOException("x", unchecked((int)0x80070000) | win32)));

    [Fact]
    public void Image_gets_its_name_only_when_complete()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gimbo-covery-img-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            Directory.CreateDirectory(dir);
            var data = new byte[3 << 20];
            new Random(7).NextBytes(data);
            using var dev = new Disk.MemoryDevice(data);

            var cancelled = Path.Combine(dir, "abbruch.img");
            Assert.Throws<OperationCanceledException>(() => Disk.Imager.Copy(dev, cancelled, null, new CancellationToken(true)));
            Assert.False(File.Exists(cancelled));
            Assert.True(File.Exists(cancelled + ".part"));

            var done = Path.Combine(dir, "fertig.img");
            var r = Disk.Imager.Copy(dev, done, null, CancellationToken.None);
            Assert.Equal(data.Length, r.Bytes);
            Assert.Equal(data, File.ReadAllBytes(done));
            Assert.False(File.Exists(done + ".part"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Prune_keeps_only_current_version()
    {
        var root = Path.Combine(Path.GetTempPath(), "gimbo-covery-prune-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            var old = Directory.CreateDirectory(Path.Combine(root, "alt")).FullName;
            var cur = Directory.CreateDirectory(Path.Combine(root, "neu")).FullName;
            File.WriteAllText(Path.Combine(old, "x.dll"), "x");
            var busy = Directory.CreateDirectory(Path.Combine(root, "laeuft")).FullName;
            File.WriteAllText(Path.Combine(busy, "a.dll"), "a");
            File.WriteAllText(Path.Combine(busy, "b.dll"), "b");
            using (File.Open(Path.Combine(busy, "b.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
                SafeFolder.PruneRuntime(root, cur);
            Assert.False(Directory.Exists(old));
            Assert.True(Directory.Exists(cur));
            // eine andere laufende Version behält alle ihre DLLs
            Assert.True(File.Exists(Path.Combine(busy, "a.dll")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
