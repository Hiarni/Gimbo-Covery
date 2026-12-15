using System.Diagnostics;

namespace GimboCovery.Core.Disk;

public sealed record ImageResult(long Bytes, long BadBytes, TimeSpan Duration);

/// <summary>Laufwerk Sektor für Sektor in eine Abbilddatei kopieren, damit ein sterbendes Laufwerk nur einmal gelesen wird.</summary>
public static class Imager
{
    /// <summary>
    /// Unlesbare Stellen kommen als Nullen (macht <see cref="FileDevice"/>). Bei Abbruch bleibt die halbe Datei liegen;
    /// ein neuer Lauf beginnt von vorn. Das Ziel darf nicht auf dem Quellgerät liegen (prüft der Aufrufer).
    /// </summary>
    public static ImageResult Copy(BlockDevice src, string targetFile, IProgress<(long Done, long Total, long Bad)>? p, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        long bad0 = src.BadBytes, pos = 0, last = -1000;
        var buf = new byte[4 << 20];
        using (var dst = new FileStream(targetFile, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
        {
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
        p?.Report((pos, src.Length, src.BadBytes - bad0));
        return new ImageResult(pos, src.BadBytes - bad0, sw.Elapsed);
    }
}
