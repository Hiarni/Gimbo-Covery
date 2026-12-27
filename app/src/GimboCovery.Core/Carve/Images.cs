using System.Globalization;
using System.Text;

namespace GimboCovery.Core.Carve;

public static partial class Carver
{
    private static readonly byte[] PngSig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static Hit? Jpeg(Src s, long at)
    {
        // so lange Strecken ganz ohne FF gibt es in Bilddaten nicht: dort liegt nichts mehr von diesem Foto
        const long max = 256L << 20, gap = 16L << 20;
        long p = at + 2;
        bool scan = false;
        DateTime? mod = null;
        while (p - at < max)
        {
            if (!s.Has(p, 2)) return scan ? Cut(s, at, "jpg", mod) : null;
            if (s[p] != 0xFF) return scan ? new Hit(p - at, "jpg", false, mod) : null;
            int m = s[p + 1];
            if (m == 0xFF)
            {
                p++;
                continue;
            }
            if (m == 0xD9) return scan ? new Hit(p + 2 - at, "jpg", true, mod) : null;
            if (m is >= 0xD0 and <= 0xD7 or 0x01)
            {
                p += 2;
                continue;
            }
            if (m is < 0xC0 or 0xD8) return scan ? new Hit(p - at, "jpg", false, mod) : null;
            long len = s.U16(p + 2);
            if (len < 2) return scan ? new Hit(p - at, "jpg", false, mod) : null;
            if (m == 0xE1 && mod is null && s.Is(p + 4, "Exif\0\0"u8)) mod = Tiff(s, p + 10, p + 2 + len)?.Modified;
            p += 2 + len;
            if (m != 0xDA) continue;
            // Bilddaten: ein Marker ist FF gefolgt von etwas anderem als 00 (Maskierung) und RST
            scan = true;
            while (true)
            {
                long ff = s.Find([0xFF], p, Math.Min(at + max, p + gap));
                if (ff < 0) return s.Length - p <= gap ? Cut(s, at, "jpg", mod) : new Hit(p - at, "jpg", false, mod);
                int nb = s[ff + 1];
                if (nb < 0) return Cut(s, at, "jpg", mod);
                if (nb == 0 || nb is >= 0xD0 and <= 0xD7)
                {
                    p = ff + 2;
                    continue;
                }
                p = ff;
                break;
            }
        }
        return null;
    }

    private static Hit? Png(Src s, long at)
    {
        long p = at + 8;
        bool data = false;
        while (p - at < (512L << 20))
        {
            if (!s.Has(p, 12)) return data ? Cut(s, at, "png") : null;
            long len = s.U32(p);
            var type = s.Span(p + 4, 4);
            if (len > int.MaxValue || !Ascii4(type) || !char.IsAsciiLetter((char)type[0])) return data ? new Hit(p - at, "png", false) : null;
            bool end = type.SequenceEqual("IEND"u8);
            data |= type.SequenceEqual("IDAT"u8);
            p += 12 + len;
            if (end) return p <= s.Length ? new Hit(p - at, "png", true) : Cut(s, at, "png");
        }
        return null;
    }

    private static Hit? Gif(Src s, long at)
    {
        long p = at + 13;
        int flags = s[at + 10];
        if ((flags & 0x80) != 0) p += 3 << ((flags & 7) + 1);
        bool image = false;
        while (p - at < (128L << 20))
        {
            int b = s[p];
            if (b < 0) return image ? Cut(s, at, "gif") : null;
            if (b == 0x3B) return image ? new Hit(p + 1 - at, "gif", true) : null;
            if (b == 0x2C)
            {
                int f = s[p + 9];
                p += 10;
                if ((f & 0x80) != 0) p += 3 << ((f & 7) + 1);
                p++; // LZW-Startgröße
                image = true;
            }
            else if (b == 0x21) p += 2;
            else return image ? new Hit(p - at, "gif", false) : null;
            // Unterblöcke bis zur Länge 0
            while (true)
            {
                int n = s[p];
                if (n < 0) return image ? Cut(s, at, "gif") : null;
                p += 1 + n;
                if (n == 0) break;
            }
        }
        return null;
    }

    private static Hit? Bmp(Src s, long at)
    {
        long size = s.U32(at + 2, true), offset = s.U32(at + 10, true), dib = s.U32(at + 14, true);
        if (s.U32(at + 6, true) != 0 || dib is not (12 or 40 or 52 or 56 or 64 or 108 or 124) || offset < 14 + dib || offset >= size || size > (512L << 20)) return null;
        if (dib >= 40)
        {
            int w = (int)s.U32(at + 18, true);
            long h = Math.Abs((long)(int)s.U32(at + 22, true));
            int bpp = (int)s.U16(at + 28, true);
            if (w is < 1 or > 65535 || h is < 1 or > 65535 || s.U16(at + 26, true) != 1 || bpp is not (1 or 4 or 8 or 16 or 24 or 32)) return null;
            // unkomprimiert: Größe muss zu den Bildzeilen passen
            if (s.U32(at + 30, true) == 0 && offset + (w * bpp + 31) / 32 * 4L * h > size) return null;
        }
        return at + size <= s.Length ? new Hit(size, "bmp", true, Proven: offset) : Cut(s, at, "bmp");
    }

    private static Hit? Tiff(Src s, long at)
    {
        var t = Tiff(s, at, at + (1L << 30));
        if (t is null) return null;
        string ext = s.Is(at + 8, "CR\x02"u8) ? "cr2"
            : s.Is(at, "IIRO"u8) ? "orf"
            : t.Dng ? "dng"
            : t.Make.StartsWith("NIKON", StringComparison.OrdinalIgnoreCase) ? "nef"
            : t.Make.StartsWith("SONY", StringComparison.OrdinalIgnoreCase) ? "arw"
            : t.Make.StartsWith("OLYMPUS", StringComparison.OrdinalIgnoreCase) ? "orf"
            : "tif";
        return at + t.End <= s.Length ? new Hit(t.End, ext, t.Whole, t.Modified, Proven: t.Whole ? 8 : 0, Parts: t.Parts) : Cut(s, at, ext, t.Modified);
    }

    private sealed record TiffInfo(long End, string Make, bool Dng, DateTime? Modified, bool Whole, HashSet<long> Parts);

    private static readonly int[] TiffTypeSize = [0, 1, 1, 2, 4, 8, 1, 1, 2, 4, 8, 4, 8, 4];

    /// <summary>Läuft alle IFDs ab (auch Exif und Unter-IFDs der RAW-Formate); Ende = größte Stelle mit Daten. null = keine echte TIFF-Struktur.</summary>
    private static TiffInfo? Tiff(Src s, long t, long limit)
    {
        bool le = s[t] == 'I';
        long first = s.U32(t + 4, le);
        if (first < 8) return null;
        long end = 8;
        string make = "";
        bool dng = false;
        DateTime? original = null, changed = null;
        var todo = new Queue<long>([first]);
        var seen = new HashSet<long>();
        var parts = new HashSet<long>();
        // mehrseitige Scans haben je Seite ein IFD
        while (todo.Count > 0 && seen.Count < 10_000)
        {
            long ifd = todo.Dequeue();
            if (!seen.Add(ifd)) continue;
            if (t + ifd + 2 > limit) return null;
            int count = (int)s.U16(t + ifd, le);
            if (count is 0 or > 1000) return null;
            end = Math.Max(end, ifd + 6 + count * 12L);
            long strips = -1, stripCounts = -1, tiles = -1, tileCounts = -1, thumb = -1;
            int stripN = 0, stripType = 0, countType = 0, tileN = 0, tileType = 0, tileCountType = 0;
            for (int i = 0; i < count; i++)
            {
                long e = t + ifd + 2 + i * 12L;
                int tag = (int)s.U16(e, le), type = (int)s.U16(e + 2, le);
                long n = s.U32(e + 4, le);
                if (type is < 1 or > 13) return null;
                long size = n * TiffTypeSize[type];
                long value = size <= 4 ? e + 8 - t : s.U32(e + 8, le);
                if (size > 4) end = Math.Max(end, value + size);
                switch (tag)
                {
                    case 273: (strips, stripN, stripType) = (value, (int)Math.Min(n, 1 << 20), type); break;
                    case 279: (stripCounts, countType) = (value, type); break;
                    case 324: (tiles, tileN, tileType) = (value, (int)Math.Min(n, 1 << 20), type); break;
                    case 325: (tileCounts, tileCountType) = (value, type); break;
                    case 513: thumb = value; break;
                    case 514 when thumb >= 0:
                        long preview = s.U32(t + thumb, le);
                        parts.Add(preview);
                        end = Math.Max(end, preview + TiffValue(s, e + 8, type, le));
                        break;
                    case 330 or 34665 or 34853 or 40965:
                        for (long k = 0; k < Math.Min(n, 32); k++)
                            todo.Enqueue(TiffValue(s, t + value + k * 4, 4, le));
                        break;
                    case 271: make = Text(s, t + value, size); break;
                    case 50706: dng = true; break;
                    case 36867: original = Date(Text(s, t + value, size)); break;
                    case 306: changed = Date(Text(s, t + value, size)); break;
                }
            }
            end = Math.Max(end, Pairs(s, t, strips, stripN, stripType, stripCounts, countType, le, parts));
            end = Math.Max(end, Pairs(s, t, tiles, tileN, tileType, tileCounts, tileCountType, le, parts));
            long nextIfd = s.U32(t + ifd + 2 + count * 12L, le);
            if (nextIfd != 0) todo.Enqueue(nextIfd);
        }
        return end > limit - t ? null : new TiffInfo(end, make, dng, original ?? changed, todo.Count == 0, parts);
    }

    private static long TiffValue(Src s, long p, int type, bool le) => type == 3 ? s.U16(p, le) : s.U32(p, le);

    /// <summary>Ende der Streifen bzw. Kacheln: größtes Offset + Länge.</summary>
    private static long Pairs(Src s, long t, long offsets, int n, int type, long counts, int countType, bool le, HashSet<long> parts)
    {
        if (offsets < 0 || counts < 0) return 0;
        long end = 0;
        int w = type == 3 ? 2 : 4, cw = countType == 3 ? 2 : 4;
        // Tabellen nacheinander lesen: im Wechsel lüde jeder Streifen den Puffer zweimal neu
        // (ein einzelner Wert steht direkt im Eintrag, offsets/counts zeigen dann schon auf ihn)
        var off = new long[n];
        for (int i = 0; i < n; i++)
        {
            off[i] = TiffValue(s, t + offsets + (long)i * w, type, le);
            if ((t + off[i]) % 512 == 0) parts.Add(off[i]); // nur dort sucht die Tiefensuche
        }
        for (int i = 0; i < n; i++) end = Math.Max(end, off[i] + TiffValue(s, t + counts + (long)i * cw, countType, le));
        return end;
    }

    private static string Text(Src s, long p, long size) => Encoding.ASCII.GetString(s.Span(p, (int)Math.Min(size, 64))).TrimEnd('\0', ' ');

    private static DateTime? Date(string exif) =>
        DateTime.TryParseExact(exif, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? Plausible(d) : null;

    private static Hit? Psd(Src s, long at)
    {
        int version = (int)s.U16(at + 4);
        int channels = (int)s.U16(at + 12), depth = (int)s.U16(at + 22);
        long h = s.U32(at + 14), w = s.U32(at + 18);
        if (version is not (1 or 2) || channels is < 1 or > 56 || h is < 1 or > 300000 || w is < 1 or > 300000 || depth is not (1 or 8 or 16 or 32) || s.U16(at + 24) > 9) return null;
        long p = at + 26;
        p += 4 + s.U32(p);
        p += 4 + s.U32(p);
        p += version == 1 ? 4 + s.U32(p) : 8 + (long)s.U64(p);
        if (p < at) return null;
        if (!s.Has(p, 2)) return Cut(s, at, "psd");
        int comp = (int)s.U16(p);
        p += 2;
        long proven = p - at;
        long rows = channels * h;
        if (comp == 0) p += rows * ((w * depth + 7) / 8);
        else if (comp == 1)
        {
            int cw = version == 1 ? 2 : 4;
            if (rows > 4_000_000) return null;
            long sum = 0;
            for (long i = 0; i < rows; i++) sum += cw == 2 ? s.U16(p + i * 2) : s.U32(p + i * 4);
            p += rows * cw + sum;
        }
        else return new Hit(p - at, "psd", false); // ZIP-gepackt: Länge nicht bestimmbar
        return p <= s.Length ? new Hit(p - at, "psd", true, Proven: proven) : Cut(s, at, "psd");
    }
}
