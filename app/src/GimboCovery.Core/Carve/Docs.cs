using System.Text;

namespace GimboCovery.Core.Carve;

public static partial class Carver
{
    private static Hit? Pdf(Src s, long at)
    {
        if (s[at + 5] is not ('1' or '2') || s[at + 6] != '.') return null;
        long max = Math.Min(at + (1L << 30), s.Length), p = at + 8, last = -1, check = (at / 512 + 1) * 512, inside = -1;
        while (true)
        {
            long eof = s.Find("%%EOF"u8, p, max);
            long other = NextFile(s, ref check, eof < 0 ? max : eof, eof >= 0, ref inside);
            if (other >= 0) return last >= 0 ? Whole() : new Hit(other - at, "pdf", false);
            if (eof < 0) return last >= 0 ? Whole() : max == s.Length ? Cut(s, at, "pdf") : null;
            long end = eof + 5;
            if (s[end] == '\r') end++;
            if (s[end] == '\n') end++;
            last = end;
            if (!PdfGoesOn(s, end)) return Whole();
            p = end;
        }

        // ab der ersten zweifelhaften Stelle sucht der Suchlauf weiter: liegt dort wirklich eine andere Datei, wird sie auch gefunden
        Hit Whole() => new(last - at, "pdf", true, Proven: inside < 0 || inside >= last ? null : inside - at);
    }

    /// <summary>Folgt nach %%EOF noch PDF (Nachträge, linearisierte Dateien)? Dann geht die Datei weiter.</summary>
    private static bool PdfGoesOn(Src s, long p)
    {
        var t = s.Span(p, 80);
        int i = 0;
        while (i < t.Length && t[i] is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t') i++;
        t = t[i..];
        return t.Length > 0 && (char.IsAsciiDigit((char)t[0]) || t.StartsWith("xref"u8) || t.StartsWith("trailer"u8) || t.StartsWith("startxref"u8) || t.StartsWith("%%EOF"u8));
    }

    /// <summary>Nächster Sektoranfang in [check, upto), an dem eine andere Datei beginnt: begrenzt Formate ohne Längenangabe. <paramref name="inside"/>: erste Stelle, die auch zum Inhalt gehören kann.</summary>
    private static long NextFile(Src s, ref long check, long upto, bool ends, ref long inside)
    {
        long stream = -1;
        for (; check < upto; check += 512)
        {
            var probe = Match(s.Span(check, Head));
            if (probe is null || Weak(probe) && !(probe(s, check) is { Complete: true } hit && hit.Size >= MinSize(hit.Ext))) continue;
            // Bild direkt nach „stream“ gehört zur PDF selbst (eingebettetes JPEG), keine neue Datei
            if (Encoding.ASCII.GetString(s.Span(check - 16, 16)).Contains("stream") || s.Is(check - 6, "Exif\0\0"u8)) continue;
            // kommt als Nächstes „endstream“, liegt die Stelle mitten in einem Datenstrom: Zufall oder Vorschaubild eines eingebetteten Fotos
            if (ends && stream < check) stream = s.Find("stream"u8, check, upto);
            if (stream >= check && s.Is(stream - 3, "end"u8))
            {
                if (inside < 0) inside = check;
                continue;
            }
            return check;
        }
        return -1;
    }

    private static Hit? Zip(Src s, long at)
    {
        const long max = 8L << 30;
        long p = at, entry = at;
        int files = 0;
        string ext = "zip";
        while (p - at < max)
        {
            if (p < entry) return files > 0 ? new Hit(entry - at, ext, false) : null; // unsinnige Länge führt zurück
            entry = p;
            if (!s.Has(p, 4)) return files > 0 ? Cut(s, at, ext) : null;
            if (s[p] != 'P' || s[p + 1] != 'K') return files > 0 ? new Hit(p - at, ext, false) : null;
            switch (s.U16(p + 2, true))
            {
                case 0x0403:
                    int flags = (int)s.U16(p + 6, true), nlen = (int)s.U16(p + 26, true), xlen = (int)s.U16(p + 28, true);
                    if (nlen is 0 or > 1024 || s.U16(p + 4, true) > 100) return files > 0 ? new Hit(p - at, ext, false) : null;
                    long csize = s.U32(p + 18, true), data = p + 30 + nlen + xlen;
                    if (csize == 0xFFFFFFFF) csize = Zip64Size(s, p + 30 + nlen, xlen);
                    string name = Encoding.UTF8.GetString(s.Span(p + 30, nlen));
                    if (ext == "zip") ext = ZipKind(s, name, data, csize, s.U16(p + 8, true) == 0);
                    files++;
                    if ((flags & 8) != 0 && csize == 0)
                    {
                        // die XML-Teile von Office-Dateien sind klein: nicht für jede zerstückelte Datei 1 GB lesen
                        bool small = name.EndsWith(".xml") || name.EndsWith(".rels");
                        p = Descriptor(s, data, data + (small ? 64L << 20 : 1L << 30));
                        if (p < 0) return small || files > 1 ? new Hit(entry - at, ext, false) : Cut(s, at, ext);
                    }
                    else
                    {
                        p = data + csize;
                        // Datenbeschreibung ohne Kennung: CRC, Größen (12 Bytes)
                        if ((flags & 8) != 0 && !s.Is(p, "PK"u8)) p += 12;
                    }
                    break;
                case 0x0807: p += 16; break;
                case 0x0201: p += 46 + s.U16(p + 28, true) + s.U16(p + 30, true) + s.U16(p + 32, true); break;
                case 0x0505: p += 6 + s.U16(p + 4, true); break;
                case 0x0606 when s.U64(p + 4, true) is var n && n <= (ulong)s.Length: p += 12 + (long)n; break;
                case 0x0706: p += 20; break;
                case 0x0605:
                    p += 22 + s.U16(p + 20, true);
                    if (files == 0) return null;
                    return p <= s.Length ? new Hit(p - at, ext, true) : Cut(s, at, ext);
                default:
                    return files > 0 ? new Hit(p - at, ext, false) : null;
            }
            if (p > s.Length) return Cut(s, at, ext);
        }
        return null;
    }

    /// <summary>Gepackte Größe aus dem ZIP64-Zusatzfeld (0x0001: erst entpackte, dann gepackte Größe).</summary>
    private static long Zip64Size(Src s, long extra, int len)
    {
        for (long q = extra; q + 4 <= extra + len;)
        {
            int id = (int)s.U16(q, true), n = (int)s.U16(q + 2, true);
            if (id == 1 && n >= 16) return (long)s.U64(q + 12, true);
            q += 4 + n;
        }
        return 0;
    }

    // shortcut: ZIP64-Datenbeschreibung (24 Bytes) wird nur erkannt, wenn ihre Größe nicht auch als 32-Bit-Wert passt; reicht für normale Archive
    /// <summary>Ende eines Eintrags ohne Größenangabe: nächste Datenbeschreibung, deren Größe zur Strecke passt.</summary>
    private static long Descriptor(Src s, long data, long limit)
    {
        for (long q = data; ;)
        {
            long k = s.Find("PK"u8, q, limit);
            if (k < 0) return -1;
            uint sig = s.U16(k + 2, true);
            long len = k - data;
            if (sig == 0x0807 && s.U32(k + 8, true) == len) return k + 16;
            if (sig == 0x0807 && (long)s.U64(k + 8, true) == len) return k + 24;
            if (sig is 0x0403 or 0x0201 && k - 12 >= data && s.U32(k - 8, true) == k - 12 - data) return k;
            q = k + 1;
        }
    }

    private static string ZipKind(Src s, string name, long data, long csize, bool stored)
    {
        if (name == "mimetype" && stored && csize is > 0 and < 100)
        {
            string mime = Encoding.ASCII.GetString(s.Span(data, (int)csize));
            return mime switch
            {
                "application/epub+zip" => "epub",
                _ when mime.EndsWith("opendocument.text") => "odt",
                _ when mime.EndsWith("opendocument.spreadsheet") => "ods",
                _ when mime.EndsWith("opendocument.presentation") => "odp",
                _ => "zip",
            };
        }
        return name.StartsWith("word/") ? "docx" : name.StartsWith("xl/") ? "xlsx" : name.StartsWith("ppt/") ? "pptx" : "zip";
    }

    private static Hit? Rar(Src s, long at)
    {
        bool v5 = s[at + 6] == 1 && s[at + 7] == 0;
        if (!v5 && s[at + 6] != 0) return null;
        long p = at + (v5 ? 8 : 7);
        int blocks = 0;
        long known = at; // Ende des letzten Blockkopfs
        while (p - at < (16L << 30))
        {
            if (!s.Has(p, 7)) return blocks > 1 ? Cut(s, at, "rar") : null;
            long next;
            bool end;
            if (v5)
            {
                long hs = Rar5Num(s, p + 4, out int l1);
                long q = p + 4 + l1;
                long type = Rar5Num(s, q, out int l2);
                q += l2;
                long fl = Rar5Num(s, q, out int l3);
                q += l3;
                if (hs is <= 0 or > (2 << 20) || type is < 1 or > 5) return blocks > 1 ? new Hit(p - at, "rar", false) : null;
                if ((fl & 1) != 0)
                {
                    Rar5Num(s, q, out int l4);
                    q += l4;
                }
                long data = (fl & 2) != 0 ? Rar5Num(s, q, out _) : 0;
                next = p + 4 + l1 + hs + data;
                end = type == 5;
            }
            else
            {
                int type = s[p + 2], fl = (int)s.U16(p + 3, true);
                long size = s.U16(p + 5, true);
                // altes RAR braucht keinen Endblock: hört die Blockkette sauber auf, ist das Archiv zu Ende
                if (size < 7 || type is < 0x72 or > 0x7B) return blocks > 1 ? new Hit(p - at, "rar", true, Proven: known - at) : null;
                long add = (fl & 0x8000) != 0 ? s.U32(p + 7, true) : 0;
                if (type == 0x74 && (fl & 0x100) != 0) add += (long)s.U32(p + 32, true) << 32;
                next = p + size + add;
                // Kopfprüfsumme: ein zufällig passendes Byte in Überschriebenem ist kein Block
                if ((ushort)Crc32(s.Span(p + 2, (int)size - 2)) == s.U16(p, true)) known = p + size;
                end = type == 0x7B;
            }
            if (next <= p) return blocks > 1 ? new Hit(p - at, "rar", false) : null;
            blocks++;
            p = next;
            if (p > s.Length) return Cut(s, at, "rar");
            if (end) return new Hit(p - at, "rar", true);
        }
        return null;
    }

    private static long Rar5Num(Src s, long p, out int len)
    {
        long v = 0;
        for (len = 0; len < 10; len++)
        {
            int b = s[p + len];
            if (b < 0) return -1;
            v |= (long)(b & 0x7F) << (7 * len);
            if ((b & 0x80) == 0)
            {
                len++;
                return v;
            }
        }
        return -1;
    }

    private static Hit? SevenZip(Src s, long at)
    {
        var start = s.Span(at + 12, 20).ToArray();
        if (s[at + 6] != 0 || start.Length < 20 || Crc32(start) != s.U32(at + 8, true)) return null;
        long off = (long)s.U64(at + 12, true), size = (long)s.U64(at + 20, true);
        if (size is <= 0 or > (64 << 20) || off is < 0 or > (64L << 30)) return null;
        long end = 32 + off + size;
        if (at + end > s.Length) return Cut(s, at, "7z");
        // die Prüfsumme des Endblocks zeigt, ob das Archiv bis dorthin noch da ist
        uint crc = 0xFFFFFFFF;
        for (long p = at + 32 + off; p < at + end;)
        {
            var b = s.Span(p, (int)Math.Min(1 << 16, at + end - p));
            if (b.IsEmpty) break;
            crc = Crc32Next(crc, b);
            p += b.Length;
        }
        return new Hit(end, "7z", ~crc == s.U32(at + 28, true));
    }

    private static readonly uint[] Crc32Table = Enumerable.Range(0, 256).Select(i =>
    {
        uint c = (uint)i;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    internal static uint Crc32(ReadOnlySpan<byte> data) => ~Crc32Next(0xFFFFFFFF, data);

    private static uint Crc32Next(uint c, ReadOnlySpan<byte> data)
    {
        foreach (var b in data) c = Crc32Table[(c ^ b) & 0xFF] ^ (c >> 8);
        return c;
    }

    private static Hit? Sqlite(Src s, long at)
    {
        long page = s.U16(at + 16);
        if (page == 1) page = 65536;
        long pages = s.U32(at + 28);
        // Seitenzahl im Kopf gilt nur, wenn „version-valid-for“ zum Änderungszähler passt
        if (page < 512 || (page & (page - 1)) != 0 || pages == 0 || s.U32(at + 24) != s.U32(at + 92) || page * pages > (64L << 30)) return null;
        long size = page * pages;
        if (at + size > s.Length) return Cut(s, at, "db");
        // Stichprobe: jede Seite beginnt mit ihrer Art (Baumseite) oder einer Seitennummer (Überlauf, frei)
        bool ok = true;
        for (long k = 1; k <= 16 && ok; k++)
        {
            long p = at + (pages - 1) * k / 16 * page;
            ok = p == at || s[p] is 1 or 2 or 3 or 4 or 5 or 10 or 13 || s.U32(p) <= pages;
        }
        return new Hit(size, "db", ok, Proven: ok ? 100 : 0);
    }

    private static Hit? Ole(Src s, long at)
    {
        int shift = (int)s.U16(at + 30, true);
        long fatCount = s.U32(at + 44, true);
        if (s.U16(at + 28, true) != 0xFFFE || shift is not (9 or 12) || fatCount is 0 or > 100000) return null;
        long ss = 1L << shift, per = ss / 4;
        long Sector(long n) => at + (n + 1) * ss;
        var fat = new List<long>();
        for (int i = 0; i < Math.Min(109, fatCount); i++) fat.Add(s.U32(at + 76 + i * 4, true));
        long difat = s.U32(at + 68, true);
        for (long d = 0, n = s.U32(at + 72, true); d < n && fat.Count < fatCount && difat < 0xFFFFFFFA; d++)
        {
            long b = Sector(difat);
            for (long k = 0; k < per - 1 && fat.Count < fatCount; k++) fat.Add(s.U32(b + k * 4, true));
            difat = s.U32(b + ss - 4, true);
        }
        long used = -1, index = 0;
        foreach (long f in fat)
        {
            if (f >= 0xFFFFFFFA) return null;
            long b = Sector(f);
            if (!s.Has(b, ss)) return null;
            for (long k = 0; k < per; k++, index++)
                if (s.U32(b + k * 4, true) != 0xFFFFFFFF) used = index;
        }
        if (used < 0) return null;
        long Next(long n) => n / per < fat.Count ? s.U32(Sector(fat[(int)(n / per)]) + n % per * 4, true) : 0xFFFFFFFE;
        string? ext = null;
        for (long dir = s.U32(at + 48, true), guard = 0; dir < 0xFFFFFFFA && guard < 64 && ext is null; dir = Next(dir), guard++)
        {
            long b = Sector(dir);
            for (long e = 0; e < ss / 128 && ext is null; e++)
            {
                int len = (int)s.U16(b + e * 128 + 64, true);
                if (len is < 2 or > 64) continue;
                string name = Encoding.Unicode.GetString(s.Span(b + e * 128, len - 2));
                ext = name switch
                {
                    "WordDocument" => "doc",
                    "Workbook" or "Book" => "xls",
                    "PowerPoint Document" => "ppt",
                    _ when name.StartsWith("__substg1.0_") || name.StartsWith("__properties_version1.0") => "msg",
                    _ => null,
                };
            }
        }
        // Andere OLE-Dateien (Thumbs.db, Installer …) sind für die Rettung kaum gefragt
        if (ext is null) return null;
        long size = (used + 2) * ss;
        return at + size <= s.Length ? new Hit(size, ext, true) : Cut(s, at, ext);
    }
}
