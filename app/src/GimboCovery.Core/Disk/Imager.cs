using System.Diagnostics;

namespace GimboCovery.Core.Disk;

public sealed record ImageResult(long Bytes, long BadBytes, TimeSpan Duration);

/// <summary>Abbild anlegen, damit ein sterbendes Laufwerk nur einmal gelesen wird.</summary>
public static class Imager
{
    /// <summary>Unlesbares wird zu Nullen. Erst unter „.part“, bei Abbruch bleibt nur die: nichts Halbes sieht wie fertig aus. Ziel nicht auf dem Quellgerät (prüft der Aufrufer).</summary>
    public static ImageResult Copy(BlockDevice src, string targetFile, IProgress<(long Done, long Total, long Bad)>? p, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        long bad0 = src.BadBytes, pos = 0, last = -1000;
        var buf = new byte[4 << 20];
        var part = targetFile + ".part";
        src.Cancel = ct;
        try
        {
            using var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
            while (pos < src.Length)
            {
                ct.ThrowIfCancellationRequested();
                int n = src.ReadAt(pos, buf.AsSpan(0, (int)Math.Min(buf.Length, src.Length - pos)));
                if (n <= 0) break;
                dst.Write(buf, 0, n);
                pos += n;
                if (sw.ElapsedMilliseconds - last >= 200)
                {
                    last = sw.ElapsedMilliseconds;
                    p?.Report((pos, src.Length, src.BadBytes - bad0));
                }
            }
        }
        finally
        {
            src.Cancel = default;
        }
        File.Move(part, targetFile, overwrite: true);
        p?.Report((pos, src.Length, src.BadBytes - bad0));
        return new ImageResult(pos, src.BadBytes - bad0, sw.Elapsed);
    }
}
