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
