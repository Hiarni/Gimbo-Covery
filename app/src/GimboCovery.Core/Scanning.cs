using GimboCovery.Core.Carve;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Fs.Fat;
using GimboCovery.Core.Fs.Ntfs;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;
using GimboCovery.Core.Windows;

namespace GimboCovery.Core;

public static class Scanning
{
    /// <summary>Dateisystem; mit <paramref name="root"/> auch Papierkorb und Schattenkopien.</summary>
    public static void Quick(BlockDevice vol, string? root, ScanContext ctx)
    {
        vol.Cancel = ctx.Token;
        try
        {
            var fs = Partitions.Detect(vol);
            // Dateisystem 0–80 %, Papierkorb bis 85 %, Schattenkopien bis 100 %
            var part = Part(ctx, 0, root is null ? 1 : 0.8);
            switch (fs)
            {
                case FsType.Ntfs:
                    NtfsScanner.Scan(vol, part);
                    break;
                case FsType.Fat12 or FsType.Fat16 or FsType.Fat32:
                    FatScanner.Scan(vol, part);
                    break;
                case FsType.ExFat:
                    ExFatScanner.Scan(vol, part);
                    break;
            }
        }
        finally
        {
            vol.Cancel = default;
        }
        if (root is null) return;
        ctx.Token.ThrowIfCancellationRequested();
        ctx.Report(0.8, L.T("Durchsucht den Papierkorb", "Searching the recycle bin"));
        RecycleBin.Scan(root, Part(ctx, 0.8, 0.85));
        ctx.Token.ThrowIfCancellationRequested();
        ShadowScan.Scan(root, Part(ctx, 0.85, 1));
    }

    /// <summary>Bei bekanntem Dateisystem nur im freien Platz: vorhandene Dateien braucht niemand doppelt.</summary>
    public static void Deep(BlockDevice dev, ScanContext ctx, bool freeOnly = true)
    {
        dev.Cancel = ctx.Token;
        try { Carver.Scan(dev, ctx, freeOnly ? FreeRanges(dev) : null); }
        finally { dev.Cancel = default; }
    }

    public static List<Extent>? FreeRanges(BlockDevice vol) => Partitions.Detect(vol) switch
    {
        FsType.Ntfs => NtfsScanner.FreeRanges(vol),
        FsType.Fat12 or FsType.Fat16 or FsType.Fat32 => FatScanner.FreeRanges(vol),
        FsType.ExFat => ExFatScanner.FreeRanges(vol),
        _ => null,
    };

    /// <summary>Bildet den Fortschritt 0…1 auf <paramref name="from"/>…<paramref name="to"/> ab.</summary>
    public static ScanContext Part(ScanContext ctx, double from, double to) =>
        new(ctx.Add, ctx.Token, (f, s) => ctx.Report(from + f * (to - from), s));
}
