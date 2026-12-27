using System.Runtime.InteropServices;
using GimboCovery.Core.Util;
using Microsoft.Win32.SafeHandles;

namespace GimboCovery.Core.Disk;

public sealed class DiskInfo
{
    public int Number { get; init; }
    public string Path => @"\\.\PhysicalDrive" + Number;
    public string Model { get; init; } = "";
    public string Bus { get; init; } = "";
    public long Size { get; init; }
    /// <summary>true = SSD, false = Festplatte, null = unbekannt.</summary>
    public bool? Ssd { get; init; }
    /// <summary>TRIM an: gelöschte Bereiche leert die SSD bald selbst.</summary>
    public bool Trim { get; init; }
    public bool Removable => Bus is "USB" or "SD" or "MMC";
    public List<VolumeEntry> Volumes { get; } = [];
}

public sealed class VolumeEntry
{
    public required DiskInfo Disk { get; init; }
    /// <summary>"E:\" oder null (ohne Buchstaben).</summary>
    public string? Root { get; init; }
    public string Label { get; init; } = "";
    public FsType Fs { get; init; }
    /// <summary>Bytes ab Datenträgeranfang; -1 = unbekannt (dann über den Buchstaben lesen).</summary>
    public long Offset { get; init; } = -1;
    public long Size { get; init; }
    public bool IsSystem { get; init; }
    /// <summary>Alle Datenträger, über die sich das Volume verteilt.</summary>
    public int[] Disks { get; init; } = [];

    /// <summary>Nur lesend: über \\.\E: oder als Ausschnitt des Datenträgers.</summary>
    public BlockDevice Open()
    {
        if (Root is not null) return FileDevice.Open(@"\\.\" + Root[..2]);
        return new SliceDevice(FileDevice.Open(Disk.Path), Offset, Size, owns: true);
    }
}

public static unsafe class Drives
{
    /// <summary>Ohne Administratorrechte fehlen Partitionen ohne Buchstaben.</summary>
    public static List<DiskInfo> List()
    {
        var disks = new List<DiskInfo>();
        for (int n = 0; n < 64; n++)
        {
            using var h = Native.Query(@"\\.\PhysicalDrive" + n);
            if (h.IsInvalid) continue;
            var (bus, model) = Describe(h);
            bool? seek = Bool(h, 7);
            disks.Add(new DiskInfo
            {
                Number = n,
                Bus = bus,
                Model = model,
                Size = Native.DiskLength(h),
                Ssd = seek is { } s ? !s : bus == "NVMe" ? true : null,
                Trim = Bool(h, 8) == true,
            });
        }

        string sys = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var d in DriveInfo.GetDrives())
        {
            if (d.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
            string root = d.Name;
            using var h = Native.Query(@"\\.\" + root[..2]);
            if (h.IsInvalid) continue;
            var (on, offset, length) = Extents(h);
            var owner = on.Length == 0 ? null : disks.FirstOrDefault(x => x.Number == on[0]);
            if (owner is null) continue;
            string label = "", fs = "";
            try
            {
                if (d.IsReady)
                {
                    label = d.VolumeLabel;
                    fs = d.DriveFormat;
                }
            }
            catch (IOException) { }
            owner.Volumes.Add(new VolumeEntry
            {
                Disk = owner,
                Root = root,
                Label = label,
                Fs = fs.ToUpperInvariant() switch
                {
                    "NTFS" => FsType.Ntfs,
                    "EXFAT" => FsType.ExFat,
                    "FAT32" => FsType.Fat32,
                    "FAT" => FsType.Fat16,
                    _ => FsType.Unknown,
                },
                Offset = offset,
                Size = length,
                IsSystem = sys.StartsWith(root, StringComparison.OrdinalIgnoreCase),
                Disks = on,
            });
        }

        // Partitionen ohne Buchstaben (formatiert, verloren, versteckt) aus der Partitionstabelle dazu
        foreach (var disk in disks)
        {
            try
            {
                using var dev = FileDevice.Open(disk.Path);
                foreach (var p in Partitions.Read(dev))
                {
                    if (disk.Volumes.Any(v => v.Offset == p.Offset)) continue;
                    var fs = Partitions.Detect(dev.Slice(p.Offset, p.Length));
                    // EFI, MSR, Wiederherstellung: für Nutzer uninteressant, solange dort kein bekanntes Dateisystem liegt
                    if (fs == FsType.Unknown && p.Kind is "EFI" or "MSR") continue;
                    disk.Volumes.Add(new VolumeEntry { Disk = disk, Offset = p.Offset, Size = p.Length, Fs = fs, Label = p.Name.Length > 0 ? p.Name : p.Kind, Disks = [disk.Number] });
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // ohne Administratorrechte: nur die Volumes mit Buchstaben
            }
            disk.Volumes.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        }
        return disks;
    }

    /// <summary>
    /// Landet Geschriebenes auf einem dieser Datenträger? (für „nicht auf dasselbe Laufwerk retten“) null = lässt sich nicht feststellen.
    /// Gefragt wird, wo der Ordner wirklich liegt: hinter eingehängten Ordnern, Verknüpfungen, SUBST-Laufwerken und Freigaben des eigenen PCs.
    /// </summary>
    public static bool? IsOn(string path, IReadOnlyCollection<int> disks)
    {
        var p = System.IO.Path.GetFullPath(path);
        while (!Directory.Exists(p) && !File.Exists(p))
        {
            if (System.IO.Path.GetDirectoryName(p) is not { } up) return null;
            p = up;
        }
        using var h = Native.OpenPath(p);
        if (h.IsInvalid) return null;
        if (Native.FinalPath(h, guid: true) is { } real && real.IndexOf('}') is var end and > 0)
        {
            using var vol = Native.Query(real[..(end + 1)]);
            var on = vol.IsInvalid ? [] : Extents(vol).Disks;
            if (on.Length == 0) return null;
            // eingehängtes Abbild oder Speicherplatz: die Datei bzw. die Platten dahinter können die Quelle sein
            return on.Any(disks.Contains) ? true : on.Any(IsVirtual) ? null : false;
        }
        const string unc = @"\\?\UNC\";
        if (Native.FinalPath(h) is { } net && net.StartsWith(unc, StringComparison.OrdinalIgnoreCase))
            return IsThisPc(net[unc.Length..].Split('\\')[0]) ? null : false;
        return null;
    }

    private static bool IsVirtual(int disk)
    {
        using var h = Native.Query(@"\\.\PhysicalDrive" + disk);
        return h.IsInvalid || Describe(h).Bus is "" or "Virtuell" or "Virtual" or "Storage Spaces";
    }

    private static bool IsThisPc(string host)
    {
        if (host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            var own = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName());
            return System.Net.Dns.GetHostAddresses(host).Any(a => System.Net.IPAddress.IsLoopback(a) || own.Contains(a));
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or ArgumentException)
        {
            return true; // nicht auszuschließen: lieber nachfragen
        }
    }

    /// <summary>Freier Platz am Ziel, auch im Netz; null = unbekannt.</summary>
    public static long? FreeSpace(string folder) => Native.GetDiskFreeSpaceExW(folder.TrimEnd('\\') + "\\", out ulong free, out _, out _) ? (long)Math.Min(free, long.MaxValue) : null;

    private static (int[] Disks, long Offset, long Length) Extents(SafeFileHandle vol)
    {
        const int size = 8 + 24 * 128;
        byte* buf = stackalloc byte[size];
        if (!Native.DeviceIoControl(vol, Native.IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, 0, buf, size, out _, IntPtr.Zero)
            && Marshal.GetLastPInvokeError() != Native.ERROR_MORE_DATA) return ([], -1, 0);
        int n = Math.Min(*(int*)buf, 128);
        if (n < 1) return ([], -1, 0);
        var disks = new int[n];
        for (int i = 0; i < n; i++) disks[i] = *(int*)(buf + 8 + 24 * i);
        return ([.. disks.Distinct()], *(long*)(buf + 16), *(long*)(buf + 24));
    }

    /// <summary>Storage-Property 7 (Suchzeit = Festplatte) oder 8 (TRIM).</summary>
    private static bool? Bool(SafeFileHandle dev, int property)
    {
        int* q = stackalloc int[3];
        q[0] = property;
        q[1] = 0;
        q[2] = 0;
        byte* o = stackalloc byte[16];
        if (!Native.DeviceIoControl(dev, Native.IOCTL_STORAGE_QUERY_PROPERTY, q, 12, o, 16, out int r, IntPtr.Zero) || r < 9) return null;
        return o[8] != 0;
    }

    private static (string Bus, string Model) Describe(SafeFileHandle dev)
    {
        int* q = stackalloc int[3];
        q[0] = 0; // StorageDeviceProperty
        q[1] = 0;
        q[2] = 0;
        const int size = 1024;
        byte* b = stackalloc byte[size];
        if (!Native.DeviceIoControl(dev, Native.IOCTL_STORAGE_QUERY_PROPERTY, q, 12, b, size, out int ret, IntPtr.Zero) || ret < 36) return ("", "");
        string Str(int offset) => offset > 0 && offset < ret ? (Marshal.PtrToStringAnsi((IntPtr)(b + offset)) ?? "").Trim() : "";
        string vendor = Str(*(int*)(b + 12));
        string product = Str(*(int*)(b + 16));
        string bus = *(int*)(b + 28) switch
        {
            1 => "SCSI",
            3 => "ATA",
            7 => "USB",
            8 => "RAID",
            10 => "SAS",
            11 => "SATA",
            12 => "SD",
            13 => "MMC",
            14 or 15 => L.T("Virtuell", "Virtual"),
            16 => "Storage Spaces",
            17 => "NVMe",
            _ => "",
        };
        return (bus, string.Join(' ', new[] { vendor, product }.Where(s => s.Length > 0)));
    }
}
