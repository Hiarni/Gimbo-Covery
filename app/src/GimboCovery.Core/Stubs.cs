// Platzhalter bis zum Zusammenführen der Bausteine; wird dann gelöscht.
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;

namespace GimboCovery.Core.Fs.Ntfs
{
    public static class NtfsScanner
    {
        public static void Scan(BlockDevice vol, ScanContext ctx) { }
        public static List<Extent>? FreeRanges(BlockDevice vol) => null;
    }
}

namespace GimboCovery.Core.Fs.Fat
{
    public static class FatScanner
    {
        public static void Scan(BlockDevice vol, ScanContext ctx) { }
        public static List<Extent>? FreeRanges(BlockDevice vol) => null;
    }

    public static class ExFatScanner
    {
        public static void Scan(BlockDevice vol, ScanContext ctx) { }
        public static List<Extent>? FreeRanges(BlockDevice vol) => null;
    }
}

namespace GimboCovery.Core.Carve
{
    public static class Carver
    {
        public static void Scan(BlockDevice dev, ScanContext ctx, IReadOnlyList<Extent>? ranges = null) { }
    }
}

