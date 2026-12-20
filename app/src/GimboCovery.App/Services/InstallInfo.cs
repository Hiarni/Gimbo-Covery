using Microsoft.Win32;

namespace GimboCovery.App.Services;

/// <summary>
/// Ein Update aus dem Programm tauscht nur die EXE; ohne Nachtrag im Uninstall-Eintrag sähen Windows und winget die alte Version.
/// Der Eintrag liegt in HKLM, schreiben darf ihn nur der Prozess mit Adminrechten.
/// </summary>
public static class InstallInfo
{
    // AppId aus installer\GimboCovery.iss, Inno Setup hängt „_is1“ an
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{75A89F7C-1CC6-4609-8A55-E4E414F1069E}_is1";

    public static void RefreshVersion(string exePath, string version)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(Key, writable: true);
            // nur die installierte EXE, nicht eine portable Kopie an anderem Ort
            if (k?.GetValue("InstallLocation") is not string dir
                || !string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetDirectoryName(Path.GetFullPath(exePath))?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                || k.GetValue("DisplayVersion") as string == version) return;
            k.SetValue("DisplayVersion", version);
        }
        catch
        {
            // ohne Nachtrag weiter
        }
    }
}
