namespace GimboCovery.Core.Util;

/// <summary>Unter „Programme“ dürfen nur Administratoren schreiben: alles, was die App mit Adminrechten lädt oder startet, liegt hier.</summary>
public static class SafeFolder
{
    public const string ExtractVar = "DOTNET_BUNDLE_EXTRACT_BASE_DIR";

    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Gimbo Covery");

    /// <summary>Hierhin entpackt die Einzeldatei-EXE ihre DLLs statt nach %TEMP%.</summary>
    public static string Runtime => Path.Combine(Root, "Laufzeit");

    /// <summary>„Ungleich“ statt „leer“: auch ein anderer Ordner aus der Umgebung zählt nicht.</summary>
    public static bool NeedsRelaunch(bool singleFile, string? extractDir) =>
        singleFile && !string.Equals(extractDir?.TrimEnd('\\'), Runtime.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Jede Version entpackt in einen eigenen Unterordner; die alten löschen.</summary>
    public static void PruneRuntime(string baseDir, string currentDir)
    {
        try
        {
            if (!Directory.Exists(baseDir)) return;
            var keep = Path.GetFullPath(currentDir).TrimEnd('\\');
            foreach (var d in Directory.GetDirectories(baseDir))
            {
                if (string.Equals(Path.GetFullPath(d).TrimEnd('\\'), keep, StringComparison.OrdinalIgnoreCase)) continue;
                // erst umbenennen: scheitert, solange eine andere laufende Version DLLs daraus offen hat, statt sie halb zu löschen
                try
                {
                    var gone = d.TrimEnd('\\') + ".weg";
                    if (!d.EndsWith(".weg", StringComparison.OrdinalIgnoreCase)) Directory.Move(d, gone);
                    else gone = d;
                    Directory.Delete(gone, true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
