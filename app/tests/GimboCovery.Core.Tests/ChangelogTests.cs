using GimboCovery.Core.Util;

namespace GimboCovery.Core.Tests;

public class ChangelogTests
{
    [Fact]
    public void Parse_reads_points_and_fix_rows_per_version()
    {
        const string md = """
            <div align="center">- kein Punkt</div>
            # Änderungen

            ## 1.1.0

            - **Neu:** Punkt eins mit [Link](https://x)
            - Punkt `zwei`

            <details>
            | Bereich | Was jetzt besser ist |
            |:--|:--|
            | <picture><img src="a.svg" alt="UI"></picture> | Fehler `A` behoben |
            </details>

            ## 1.0.0

            - Start
            """;
        var e = Changelog.Parse(md);
        Assert.Equal(["1.1.0", "1.0.0"], e.Select(x => x.Version));
        Assert.Equal(["Neu: Punkt eins mit Link", "Punkt zwei"], e[0].Points);
        Assert.Equal("Fehler A behoben", Assert.Single(e[0].Fixes).Text);
        Assert.Equal(["Start"], e[1].Points);
        Assert.Empty(e[1].Fixes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Built_in_changelog_starts_with_this_version(bool german)
    {
        var e = Changelog.Load(german);
        Assert.NotEmpty(e);
        Assert.NotEmpty(e[0].Points);
        // die Version steht in der Projektdatei der App: ohne Changelog-Eintrag dazu schlägt der Test fehl
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "GimboCovery.App", "GimboCovery.App.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var csproj = File.ReadAllText(Path.Combine(dir.FullName, "src", "GimboCovery.App", "GimboCovery.App.csproj"));
        Assert.Contains($"<Version>{e[0].Version}</Version>", csproj);
    }

    [Fact]
    public void Both_languages_have_the_same_shape()
    {
        Assert.Equal(Changelog.Load(true).Select(e => (e.Version, e.Points.Length, e.Fixes.Length)),
                     Changelog.Load(false).Select(e => (e.Version, e.Points.Length, e.Fixes.Length)));
    }

    [Fact]
    public void News_takes_the_points_of_the_chosen_language()
    {
        // Aufbau wie die Release-Notizen aus der CI, mit Setup-Hinweis, Prüfsummen und Signaturblock
        const string notes = """
            ### <img src="de.svg" alt="DE"> Deutsch

            * Updates sind **signiert**
            * Changelog eingebaut

            **Setup** (empfohlen): `x.exe` ausführen

            ### <img src="gb.svg" alt="GB"> English

            * Updates are **signed**

            ---

            | Datei / File | SHA-256 |
            |---|---|

            <!-- gimbo-signature
            x.zip abc=
            -->
            """;
        Assert.Equal(["Updates sind signiert", "Changelog eingebaut"], Changelog.News(notes, true));
        Assert.Equal(["Updates are signed"], Changelog.News(notes, false));
        Assert.Empty(Changelog.News(null, true));
        // fremde Notizen ohne Abschnitte: alle Punkte
        Assert.Equal(["a", "b"], Changelog.News("* a\n* b\n", false));
    }
}
