using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GimboCovery.Core.Disk;

internal static unsafe class Native
{
    public const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2;
    public const uint OPEN_EXISTING = 3;
    public const uint IOCTL_DISK_GET_LENGTH_INFO = 0x0007405C;
    public const uint IOCTL_DISK_GET_DRIVE_GEOMETRY = 0x00070000;
    public const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    public const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;
    public const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000;
    public const int ERROR_MORE_DATA = 234;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool DeviceIoControl(SafeFileHandle h, uint code, void* inBuf, int inSize, void* outBuf, int outSize, out int returned, IntPtr overlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool GetVolumeInformationW(string root, char* name, int nameSize, out uint serial, out uint maxComp, out uint flags, char* fs, int fsSize);

    public static long DeviceLength(SafeFileHandle h)
    {
        long len;
        if (!DeviceIoControl(h, IOCTL_DISK_GET_LENGTH_INFO, null, 0, &len, 8, out _, IntPtr.Zero))
            throw new IOException("IOCTL_DISK_GET_LENGTH_INFO", Marshal.GetLastPInvokeError());
        return len;
    }

    /// <summary>Bytes je Sektor (DISK_GEOMETRY.BytesPerSector), 512 wenn unbekannt.</summary>
    public static int SectorSize(SafeFileHandle h)
    {
        byte* g = stackalloc byte[24];
        return DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY, null, 0, g, 24, out int r, IntPtr.Zero) && r >= 24 ? *(int*)(g + 20) : 512;
    }

    /// <summary>Handle nur für Abfragen (ohne Leserecht, geht auch ohne Administratorrechte).</summary>
    public static SafeFileHandle Query(string path) => CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
}
