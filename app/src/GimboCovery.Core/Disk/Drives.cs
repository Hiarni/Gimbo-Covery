using System.Runtime.InteropServices;
using GimboCovery.Core.Util;
using Microsoft.Win32.SafeHandles;

namespace GimboCovery.Core.Disk;

/// <summary>Ein Datenträger mit seinen Volumes, wie die Startseite sie zeigt.</summary>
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

/// <summary>Volume (Partition) eines Datenträgers, mit oder ohne Laufwerksbuchstaben.</summary>
public sealed class VolumeEntry
{
    public required DiskInfo Disk { get; init; }
    /// <summary>"E:\" oder null (ohne Buchstaben, z. B. verlorene oder formatierte Partition).</summary>
    public string? Root { get; init; }
    public string Label { get; init; } = "";
    public FsType Fs { get; init; }
    /// <summary>Bytes ab Datenträgeranfang; -1 = unbekannt (dann über den Buchstaben lesen).</summary>
    public long Offset { get; init; } = -1;
    public long Size { get; init; }
    public bool IsSystem { get; init; }

    /// <summary>Nur lesend öffnen: über den Buchstaben (\\.\E:) oder als Ausschnitt des Datenträgers.</summary>
    public BlockDevice Open()
    {
        if (Root is not null) return FileDevice.Open(@"\\.\" + Root[..2]);
        var disk = FileDevice.Open(Disk.Path);
        return new OwnedSlice(disk, Offset, Size);
    }

    /// <summary>Ausschnitt, der sein Gerät beim Schließen mitnimmt.</summary>
    private sealed class OwnedSlice(BlockDevice disk, long offset, long size) : BlockDevice
    {
        private readonly SliceDevice _s = new(disk, offset, size);
        public override long Length => _s.Length;
        public override int ReadAt(long o, Span<byte> d) => _s.ReadAt(o, d);
        public override void Dispose()
        {
            disk.Dispose();
            base.Dispose();
        }
    }
}

public static unsafe class Drives
{
    /// <summary>Alle Datenträger mit ihren Volumes. Ohne Administratorrechte fehlen Partitionen ohne Buchstaben.</summary>
    public static List<DiskInfo> List()
    {
        var disks = new List<DiskInfo>();
        for (int n = 0; n < 64; n++)
        {
            using var h = Native.Query(@"\\.\PhysicalDrive" + n);
            if (h.IsInvalid) continue;
            var (bus, model) = Describe(h);
            long size = 0;
            try { size = Native.DeviceLength(h); } catch (IOException) { }
            bool? seek = Bool(h, 7);
            disks.Add(new DiskInfo
            {
                Number = n,
                Bus = bus,
                Model = model,
                Size = size,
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
            var (disk, offset, length) = Extents(h);
            var owner = disks.FirstOrDefault(x => x.Number == disk);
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
                    disk.Volumes.Add(new VolumeEntry { Disk = disk, Offset = p.Offset, Size = p.Length, Fs = fs, Label = p.Name.Length > 0 ? p.Name : p.Kind });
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

    /// <summary>Datenträgernummer eines Ordners (für „nicht auf dasselbe Laufwerk retten“); -1 = unbekannt.</summary>
    public static int DiskOf(string path)
    {
        var root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(path));
        if (root is null || root.Length < 2 || root[1] != ':') return -1;
        using var h = Native.Query(@"\\.\" + root[..2]);
        return h.IsInvalid ? -1 : Extents(h).Disk;
    }

    private static (int Disk, long Offset, long Length) Extents(SafeFileHandle vol)
    {
        byte* buf = stackalloc byte[256];
        // über mehrere Platten verteilte Volumes: die erste zählt (MORE_DATA liefert sie trotzdem)
        if (!Native.DeviceIoControl(vol, Native.IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, 0, buf, 256, out _, IntPtr.Zero)
            && Marshal.GetLastPInvokeError() != Native.ERROR_MORE_DATA) return (-1, -1, 0);
        if (*(int*)buf < 1) return (-1, -1, 0);
        return (*(int*)(buf + 8), *(long*)(buf + 16), *(long*)(buf + 24));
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
