using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GimboCovery.Core.Disk;

internal static unsafe class Native
{
    public const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2;
    public const uint OPEN_EXISTING = 3, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
    public const uint IOCTL_DISK_GET_LENGTH_INFO = 0x0007405C;
    public const uint IOCTL_DISK_GET_DRIVE_GEOMETRY = 0x00070000;
    public const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x000700A0;
    public const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    public const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;
    public const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000;
    public const int ERROR_MORE_DATA = 234;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool DeviceIoControl(SafeFileHandle h, uint code, void* inBuf, int inSize, void* outBuf, int outSize, out int returned, IntPtr overlapped);

    public static long DeviceLength(SafeFileHandle h)
    {
        long len;
        if (!DeviceIoControl(h, IOCTL_DISK_GET_LENGTH_INFO, null, 0, &len, 8, out _, IntPtr.Zero))
            throw new IOException("IOCTL_DISK_GET_LENGTH_INFO", Marshal.GetLastPInvokeError());
        return len;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, char* path, uint chars, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetDiskFreeSpaceExW(string dir, out ulong free, out ulong total, out ulong totalFree);

    /// <summary>Größe eines ganzen Datenträgers; geht im Gegensatz zu <see cref="DeviceLength"/> ohne Leserecht. 0 = unbekannt.</summary>
    public static long DiskLength(SafeFileHandle h)
    {
        byte* g = stackalloc byte[256];
        return DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, 0, g, 256, out int r, IntPtr.Zero) && r >= 32 ? *(long*)(g + 24) : 0;
    }

    /// <summary>Wo die Datei wirklich liegt, eingehängte Ordner und Verknüpfungen aufgelöst; mit <paramref name="guid"/> als \\?\Volume{…}\… (nicht im Netz). null = unbekannt.</summary>
    public static string? FinalPath(SafeFileHandle h, bool guid = false)
    {
        var buf = new char[32768];
        fixed (char* p = buf)
        {
            uint n = GetFinalPathNameByHandleW(h, p, (uint)buf.Length, guid ? 1u : 0u);
            return n == 0 || n >= buf.Length ? null : new string(p, 0, (int)n);
        }
    }

    /// <summary>Datei oder Ordner, nur um danach zu fragen.</summary>
    public static SafeFileHandle OpenPath(string path) => CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE | 4, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);

    /// <summary>DISK_GEOMETRY.BytesPerSector, 512 wenn unbekannt.</summary>
    public static int SectorSize(SafeFileHandle h)
    {
        byte* g = stackalloc byte[24];
        return DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY, null, 0, g, 24, out int r, IntPtr.Zero) && r >= 24 ? *(int*)(g + 20) : 512;
    }

    /// <summary>Ohne Leserecht, geht darum auch ohne Administratorrechte.</summary>
    public static SafeFileHandle Query(string path) => CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
}
