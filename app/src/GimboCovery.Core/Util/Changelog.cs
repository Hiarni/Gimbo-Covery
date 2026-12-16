using System.Text.RegularExpressions;

namespace GimboCovery.Core.Util;

/// <summary>
/// Der Changelog ist ins Programm eingebaut, damit jede Version offline lesbar bleibt (auf GitHub bleibt nur das neueste Release).
/// Dazu die Hauptpunkte eines neuen Releases aus seinen Notizen. Wie Gimbo Wall (Services/ChangelogNotes.cs, ReleaseNotes.cs).
/// </summary>
public static partial class Changelog
{
    public sealed record Entry(string Version, string[] Points, string[] Fixes);

    public static IReadOnlyList<Entry> Load(bool german)
    {
        using var stream = typeof(Changelog).Assembly.GetManifestResourceStream(german ? "Changelog.de.md" : "Changelog.en.md");
        return stream is null ? [] : Parse(new StreamReader(stream).ReadToEnd());
    }

    public static IReadOnlyList<Entry> Parse(string markdown)
    {
        var entries = new List<Entry>();
        string? version = null;
        List<string> points = [], fixes = [];
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                version = line[3..].Trim();
            }
            else if (version is null) continue;
            else if (line.StartsWith("- ", StringComparison.Ordinal)) points.Add(Clean(line[2..]));
            // Zeilen der Fehlerbehebungen: „| <Abzeichen> | Text |“; Kopf- und Trennzeile haben kein Abzeichen
            else if (FixRow().Match(line) is { Success: true } row) fixes.Add(Clean(row.Groups["text"].Value));
        }
        Flush();
        return entries;

        void Flush()
        {
            if (version is not null) entries.Add(new Entry(version, [.. points], [.. fixes]));
            points = [];
            fixes = [];
        }
    }

    /// <summary>Hauptpunkte („* “) aus dem Abschnitt „### … Deutsch“ bzw. „… English“ der Release-Notizen, höchstens vier.</summary>
    public static string[] News(string? notes, bool german)
    {
        if (string.IsNullOrWhiteSpace(notes)) return [];
        string wanted = german ? "Deutsch" : "English", other = german ? "English" : "Deutsch";
        bool sections = notes.Contains("# ", StringComparison.Ordinal) && notes.Contains(wanted, StringComparison.Ordinal);
        bool inside = !sections;
        var list = new List<string>();
        foreach (var raw in notes.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                if (line.Contains(wanted, StringComparison.Ordinal)) inside = true;
                else if (line.Contains(other, StringComparison.Ordinal)) inside = false;
            }
            else if (inside && line.StartsWith("* ", StringComparison.Ordinal) && Clean(line[2..]) is { Length: > 0 } text) list.Add(text);
        }
        return [.. list.Distinct().Take(4)];
    }

    /// <summary>Markdown für die Anzeige entfernen: Links, fett, Code.</summary>
    public static string Clean(string line) =>
        Link().Replace(line, "$1").Replace("**", "").Replace("__", "").Replace("`", "").Trim().TrimEnd(':').TrimEnd();

    [GeneratedRegex(@"^\|\s*<picture>.*?</picture>\s*\|(?<text>.*)\|\s*$")]
    private static partial Regex FixRow();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial Regex Link();
}
