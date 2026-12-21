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

    [Theory]
    [InlineData(21, true)] // nicht bereit
    [InlineData(433, true)] // Gerät existiert nicht
    [InlineData(1167, true)] // Gerät nicht angeschlossen
    [InlineData(23, false)] // CRC-Fehler: defekter Sektor
    [InlineData(1117, false)] // E/A-Gerätefehler
    public void Unplugged_drive_is_not_a_bad_sector(int win32, bool gone) =>
        Assert.Equal(gone, Disk.FileDevice.Gone(new IOException("x", unchecked((int)0x80070000) | win32)));

    [Fact]
    public void Prune_keeps_only_current_version()
    {
        var root = Path.Combine(Path.GetTempPath(), "gimbo-covery-prune-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            var old = Directory.CreateDirectory(Path.Combine(root, "alt")).FullName;
            var cur = Directory.CreateDirectory(Path.Combine(root, "neu")).FullName;
            File.WriteAllText(Path.Combine(old, "x.dll"), "x");
            SafeFolder.PruneRuntime(root, cur);
            Assert.False(Directory.Exists(old));
            Assert.True(Directory.Exists(cur));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
