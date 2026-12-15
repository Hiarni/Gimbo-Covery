using Microsoft.Win32;

namespace GimboCovery.App.Services;

/// <summary>Setup-Installation (auch über winget): nach einem Update aus dem Programm (tauscht nur die EXE) die Version unter
/// „Apps“ nachziehen, sonst sähen Windows und „winget upgrade“ noch die alte. Das Setup installiert je Benutzer, der Eintrag ist schreibbar.</summary>
public static class InstallInfo
{
    // AppId aus installer\GimboCovery.iss, Inno Setup hängt „_is1“ an
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6C6D0022-A522-4F8C-B35D-AD8BD45243D4}_is1";

    public static void RefreshVersion(string exePath, string version)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true);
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
