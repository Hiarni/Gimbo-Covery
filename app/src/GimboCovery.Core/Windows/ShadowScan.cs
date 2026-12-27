using System.IO.Enumeration;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Windows;

/// <summary>Device wie \\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy3.</summary>
public sealed record Snapshot(string Device, DateTime Created);

/// <summary>Dateien, die es heute nicht mehr gibt oder die sich seitdem geändert haben.</summary>
public static class ShadowScan
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeNameForVolumeMountPointW(string mountPoint, StringBuilder name, int size);

    /// <summary>Neueste zuerst; leer ohne Administratorrechte.</summary>
    public static List<Snapshot> List(string root)
    {
        var list = new List<Snapshot>();
        var sb = new StringBuilder(64);
        if (!GetVolumeNameForVolumeMountPointW(root.EndsWith('\\') ? root : root + "\\", sb, sb.Capacity)) return list;
        string guid = sb.ToString();
        try
        {
            using var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT DeviceObject, VolumeName, InstallDate FROM Win32_ShadowCopy");
            s.Options.Timeout = TimeSpan.FromSeconds(15);
            foreach (ManagementObject o in s.Get())
            {
                using (o)
                {
                    if (!string.Equals(o["VolumeName"] as string, guid, StringComparison.OrdinalIgnoreCase) || o["DeviceObject"] is not string dev) continue;
                    DateTime t = default;
                    try { if (o["InstallDate"] is string d) t = ManagementDateTimeConverter.ToDateTime(d); }
                    catch (FormatException) { }
                    list.Add(new Snapshot(dev, t));
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            return [];
        }
        return [.. list.OrderByDescending(x => x.Created)];
    }

    public static void Scan(string root, ScanContext ctx, string subFolder = "Users") => Scan(root, List(root), ctx, subFolder);

    internal static void Scan(string root, IReadOnlyList<Snapshot> snaps, ScanContext ctx, string subFolder)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var opts = new System.IO.EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        for (int i = 0; i < snaps.Count; i++)
        {
            var snap = snaps[i];
            ctx.Report((double)i / snaps.Count, L.T($"Liest die Schattenkopie vom {snap.Created:d}", $"Reading the shadow copy from {snap.Created:d}"));
            // Datenlaufwerke haben kein „Users“: dort alles
            string device = snap.Device.TrimEnd('\\') + "\\", below = Directory.Exists(device + subFolder) ? subFolder : "";
            string top = device + below;
            try
            {
                var files = new FileSystemEnumerable<(string Full, long Size, DateTime Time)>(top,
                    (ref FileSystemEntry e) => (e.ToFullPath(), e.Length, e.LastWriteTimeUtc.UtcDateTime), opts)
                {
                    ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory,
                    ShouldRecursePredicate = (ref FileSystemEntry e) => !Skip(e.FileName),
                };
                foreach (var f in files)
                {
                    ctx.Token.ThrowIfCancellationRequested();
                    string rel = below + f.Full[top.Length..];
                    var live = new FileInfo(Path.Combine(root, rel));
                    string? note = !live.Exists ? L.T("gelöscht", "deleted")
                        : live.Length != f.Size || Math.Abs((live.LastWriteTimeUtc - f.Time).TotalSeconds) > 2 ? L.T("ältere Fassung", "older version")
                        : null;
                    // erst nach dem Vergleich merken: gleicht die neueste Kopie dem heutigen Stand, zählt die ältere davor
                    if (note is null || !seen.Add(rel)) continue;
                    string full = f.Full;
                    ctx.Add(new FoundFile
                    {
                        Name = Path.GetFileName(rel),
                        Folder = Path.GetDirectoryName(rel) ?? "",
                        Size = f.Size,
                        Modified = f.Time.ToLocalTime(),
                        Origin = Origin.ShadowCopy,
                        Chance = Chance.Good,
                        Note = L.T($"{note}, Stand vom {snap.Created:g}", $"{note}, as of {snap.Created:g}"),
                        Open = () => File.OpenRead(full),
                    });
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Schattenkopie verschwunden oder Ordner fehlt darin: nächste
            }
        }
    }

    /// <summary>Programmdaten, Zwischenspeicher und Temp-Ordner: viel Masse, ändert sich ständig, nichts, was jemand zurückhaben will.</summary>
    internal static bool Skip(ReadOnlySpan<char> dir) =>
        dir.Equals("AppData", StringComparison.OrdinalIgnoreCase) || dir.StartsWith("$") || dir.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
        || dir.Equals("Temp", StringComparison.OrdinalIgnoreCase) || dir.Equals("INetCache", StringComparison.OrdinalIgnoreCase)
        || dir.Contains("cache", StringComparison.OrdinalIgnoreCase);
}
