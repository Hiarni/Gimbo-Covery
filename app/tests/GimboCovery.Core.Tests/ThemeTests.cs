using System.Xml.Linq;
using GimboCovery.Core.Settings;

namespace GimboCovery.Core.Tests;

public class ThemeTests
{
    private static HashSet<string> Keys(string theme)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "GimboCovery.App", "Themes"))) dir = dir.Parent;
        Assert.NotNull(dir);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(dir.FullName, "src", "GimboCovery.App", "Themes", theme + ".xaml")).Root!.Elements().Select(e => e.Attribute(x + "Key")!.Value).ToHashSet();
    }

    // eine fehlende Farbe fiele erst auf, wenn die Seite mit ihr in diesem Design geöffnet wird
    [Fact]
    public void Every_theme_has_every_colour()
    {
        Assert.Empty(Keys("Dark").Except(Keys("Light")));
        Assert.Empty(Keys("Light").Except(Keys("Warm")));
    }

    [Theory]
    [InlineData(ThemeMode.System)]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Warm)]
    [InlineData(ThemeMode.Dark)]
    public void Theme_survives_saving(ThemeMode mode)
    {
        var dir = Path.Combine(Path.GetTempPath(), "gimbo-theme-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(dir);
            Assert.True(store.TrySave(new AppSettings { Theme = mode }));
            Assert.Equal(mode, store.Load().Theme);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
