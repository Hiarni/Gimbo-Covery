using System.Diagnostics;

namespace GimboCovery.App.Services;

public static class Shell
{
    /// <summary>Ordner oder Webseite über den laufenden Explorer öffnen, also mit normalen Rechten; direkt gestartet liefe auch der Browser als Administrator.</summary>
    public static void Open(string target) =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{target}\"") { UseShellExecute = false })?.Dispose();
}
