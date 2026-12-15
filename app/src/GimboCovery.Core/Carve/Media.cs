using System.Numerics;
using System.Text;

namespace GimboCovery.Core.Carve;

public static partial class Carver
{
    // ---------- ISO-BMFF: MP4, MOV, HEIC, AVIF, CR3, 3GP, M4A ----------

    private static readonly HashSet<string> BmffTop =
        ["ftyp", "moov", "mdat", "free", "skip", "wide", "uuid", "meta", "pdin", "moof", "mfra", "styp", "sidx", "ssix", "prft", "udta", "pnot", "junk", "emsg"];

    private static Hit? Bmff(Src s, long at)
    {
        string brand = Encoding.ASCII.GetString(s.Span(at + 8, 4));
        string compat = Encoding.ASCII.GetString(s.Span(at + 16, (int)s.U32(at) - 16));
        string ext = brand switch
        {
            "qt  " => "mov",
            "crx " => "cr3",
            "avif" or "avis" => "avif",
            "heic" or "heix" or "heim" or "heis" or "hevc" or "hevx" or "heif" => "heic",
            "mif1" or "msf1" => compat.Contains("avif") ? "avif" : "heic",
            "M4A " or "M4B " or "M4P " => "m4a",
            "M4V " or "M4VH" or "M4VP" => "m4v",
            _ when brand.StartsWith("3gp") || brand.StartsWith("3g2") => "3gp",
            _ => "mp4",
        };
        long p = at;
        bool head = false, data = false;
        DateTime? mod = null;
        while (p - at < (64L << 30))
        {
            if (!s.Has(p, 8)) return new Hit(Math.Min(p, s.Length) - at, ext, head && data && p <= s.Length, mod);
            long size = s.U32(p);
            string type = Encoding.ASCII.GetString(s.Span(p + 4, 4));
            if (!BmffTop.Contains(type)) return new Hit(p - at, ext, head && data, mod);
            if (size == 1) size = (long)s.U64(p + 8);
            else if (size == 0) return Cut(s, at, ext, mod); // reicht bis zum Dateiende: Länge unbekannt
            if (size < 8) return new Hit(p - at, ext, false, mod);
            if (type == "moov")
            {
                head = true;
                mod ??= Mvhd(s, p);
            }
            head |= type == "meta";
            data |= type is "mdat" or "moof";
            p += size;
            if (p > s.Length) return Cut(s, at, ext, mod);
        }
        return null;
    }

    /// <summary>Aufnahmezeit aus mvhd (Sekunden seit 1904), meist das erste Kind von moov.</summary>
    private static DateTime? Mvhd(Src s, long moov)
    {
        if (!s.Is(moov + 12, "mvhd"u8)) return null;
        ulong secs = s[moov + 16] == 1 ? s.U64(moov + 20) : s.U32(moov + 20);
        return secs is 0 or > 6_000_000_000 ? null : Plausible(new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(secs).ToLocalTime());
    }

    // ---------- RIFF: AVI, WAV, WEBP ----------

    private static Hit? Riff(Src s, long at)
    {
        string? ext = Encoding.ASCII.GetString(s.Span(at + 8, 4)) switch
        {
            "AVI " => "avi",
            "WAVE" => "wav",
            "WEBP" => "webp",
            _ => null,
        };
        long size = s.U32(at + 4, true) + 8L;
        if (ext is null || size < 20 || !Ascii4(s.Span(at + 12, 4))) return null;
        long p = at + size + (size & 1);
        // OpenDML: AVIs über 1 GB gehen in weiteren RIFF-AVIX-Blöcken weiter
        while (ext == "avi" && s.Is(p, "RIFF"u8) && s.Is(p + 8, "AVIX"u8))
        {
            long n = s.U32(p + 4, true) + 8L;
            p += n + (n & 1);
        }
        return p <= s.Length ? new Hit(p - at, ext, true) : Cut(s, at, ext);
    }

    // ---------- EBML: MKV, WEBM ----------

    private static readonly HashSet<long> MkvTop = [0x114D9B74, 0x1549A966, 0x1654AE6B, 0x1F43B675, 0x1C53BB6B, 0x1941A469, 0x1043A770, 0x1254C367, 0xEC, 0xBF];

    /// <summary>EBML-Zahl; als Größe ohne Längenmarkierung, long.MaxValue = „unbekannte Größe“; -1 = ungültig.</summary>
    private static long Vint(Src s, long p, out int len, bool id = false)
    {
        len = 0;
        int b = s[p];
        if (b <= 0) return -1;
        int n = BitOperations.LeadingZeroCount((uint)b) - 23;
        if (n > 8) return -1;
        int mask = 0xFF >> n;
        long v = id ? b : b & mask;
        bool ones = (b & mask) == mask;
        for (int i = 1; i < n; i++)
        {
            int c = s[p + i];
            if (c < 0) return -1;
            v = (v << 8) | (uint)c;
            ones &= c == 0xFF;
        }
        len = n;
        return !id && ones ? long.MaxValue : v;
    }

    private static Hit? Ebml(Src s, long at)
    {
        long p = at + 4;
        long hs = Vint(s, p, out int l);
        if (hs is <= 0 or > 4096) return null;
        p += l;
        long hend = p + hs;
        string ext = "mkv";
        while (p < hend)
        {
            long id = Vint(s, p, out int il, true);
            long sz = Vint(s, p + il, out int sl);
            if (id < 0 || sz is < 0 or > 4096) return null;
            p += il + sl;
            if (id == 0x4282 && Encoding.ASCII.GetString(s.Span(p, (int)sz)).TrimEnd('\0') == "webm") ext = "webm";
            p += sz;
        }
        p = hend;
        if (Vint(s, p, out int gl, true) != 0x18538067) return null;
        long seg = Vint(s, p + gl, out int ssl);
        if (seg < 0) return null;
        p += gl + ssl;
        if (seg != long.MaxValue)
            return p + seg <= s.Length ? new Hit(p + seg - at, ext, true) : Cut(s, at, ext);
        // Segment ohne Größe (Live-Aufnahme): Kinder ablaufen, bis etwas Fremdes kommt
        bool clusters = false;
        while (p - at < (64L << 30))
        {
            long id = Vint(s, p, out int il, true);
            if (id < 0 || !MkvTop.Contains(id)) return new Hit(Math.Min(p, s.Length) - at, ext, clusters);
            long sz = Vint(s, p + il, out int sl);
            if (sz is < 0 or long.MaxValue) return Cut(s, at, ext);
            clusters |= id == 0x1F43B675;
            p += il + sl + sz;
            if (p > s.Length) return Cut(s, at, ext);
        }
        return null;
    }

    // ---------- MP3 ----------

    private static readonly int[] V1L3 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] V2L3 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    /// <summary>Länge des MPEG-Layer-III-Frames, der bei i beginnt; 0 = kein Frame.</summary>
    private static int Mp3Frame(ReadOnlySpan<byte> h, int i)
    {
        if (i + 4 > h.Length || h[i] != 0xFF || (h[i + 1] & 0xE0) != 0xE0) return 0;
        int ver = (h[i + 1] >> 3) & 3, layer = (h[i + 1] >> 1) & 3;
        int bi = h[i + 2] >> 4, si = (h[i + 2] >> 2) & 3;
        if (ver == 1 || layer != 1 || bi is 0 or 15 || si == 3) return 0;
        int sr = (si switch { 0 => 44100, 1 => 48000, _ => 32000 }) >> (ver == 3 ? 0 : ver == 2 ? 1 : 2);
        int br = (ver == 3 ? V1L3 : V2L3)[bi] * 1000;
        return (ver == 3 ? 144 : 72) * br / sr + ((h[i + 2] >> 1) & 1);
    }

    private static Hit? Mp3(Src s, long at)
    {
        long p = at;
        bool id3 = s.Is(at, "ID3"u8);
        if (id3)
        {
            var h = s.Span(at, 10);
            if (h.Length < 10 || h[3] is < 2 or > 4 || (h[6] | h[7] | h[8] | h[9]) >= 0x80) return null;
            p = at + 10 + ((h[6] << 21) | (h[7] << 14) | (h[8] << 7) | h[9]) + ((h[5] & 0x10) != 0 ? 10 : 0);
            // Füllbytes zwischen Tag und erstem Frame
            long limit = p + 4096;
            while (p < limit && Mp3Frame(s.Span(p, 4), 0) == 0) p++;
            if (p >= limit) return null;
        }
        int frames = 0;
        int b1 = s[p + 1] & 0xFE, rate = (s[p + 2] >> 2) & 3;
        while (p - at < (1L << 30))
        {
            int len = Mp3Frame(s.Span(p, 4), 0);
            if (len == 0 || (s[p + 1] & 0xFE) != b1 || ((s[p + 2] >> 2) & 3) != rate) break;
            frames++;
            p += len;
        }
        if (frames < (id3 ? 2 : 20)) return null;
        if (p > s.Length) return Cut(s, at, "mp3");
        if (s.Is(p, "TAG"u8)) p += 128;
        return p <= s.Length ? new Hit(p - at, "mp3", true) : Cut(s, at, "mp3");
    }

    // ---------- FLAC ----------

    private static Hit? Flac(Src s, long at)
    {
        long p = at + 4, total = 0;
        int maxFrame = 0, blockSize = 0;
        for (bool first = true, last = false; !last; first = false)
        {
            if (!s.Has(p, 4)) return null;
            int h = s[p], type = h & 0x7F;
            last = (h & 0x80) != 0;
            long len = s.U32(p) & 0xFFFFFF;
            if (first && (type != 0 || len != 34) || type == 127) return null;
            if (type == 0)
            {
                var b = s.Span(p + 4, 34);
                if (b.Length < 34) return null;
                blockSize = (b[2] << 8) | b[3];
                maxFrame = (b[7] << 16) | (b[8] << 8) | b[9];
                total = ((long)(b[13] & 0x0F) << 32) | ((long)b[14] << 24) | ((long)b[15] << 16) | ((long)b[16] << 8) | b[17];
            }
            p += 4 + len;
        }
        if (FlacHeader(s, p, out _) == 0) return null;
        long limit = maxFrame > 0 ? maxFrame + 64 : 1 << 20, samples = 0;
        while (true)
        {
            int hlen = FlacHeader(s, p, out int block);
            samples += block;
            // Frame-Ende: dort, wo die CRC-16 über den Frame zu den folgenden zwei Bytes passt und der nächste Frame beginnt
            ushort crc = 0;
            for (long q = p; q < p + hlen; q++) crc = Crc16(crc, (byte)s[q]);
            long firstMatch = -1, next = -1;
            for (long q = p + hlen; q < p + limit; q++)
            {
                int b = s[q];
                if (b < 0) break;
                if ((crc >> 8) == b && (crc & 0xFF) == s[q + 1])
                {
                    if (firstMatch < 0) firstMatch = q + 2;
                    if (FlacHeader(s, q + 2, out _) > 0)
                    {
                        next = q + 2;
                        break;
                    }
                }
                crc = Crc16(crc, (byte)b);
            }
            if (next > 0)
            {
                p = next;
                if (p - at > (2L << 30)) return null;
                continue;
            }
            if (firstMatch < 0) return s.Has(p, limit) ? new Hit(p - at, "flac", false) : Cut(s, at, "flac");
            return new Hit(firstMatch - at, "flac", total == 0 || samples >= total);
        }
    }

    /// <summary>Länge eines gültigen FLAC-Frame-Kopfs (mit passender CRC-8) bei p, sonst 0.</summary>
    private static int FlacHeader(Src s, long p, out int block)
    {
        block = 0;
        var h = s.Span(p, 16);
        if (h.Length < 6 || h[0] != 0xFF || (h[1] & 0xFE) != 0xF8) return 0;
        int bs = h[2] >> 4, sr = h[2] & 15;
        if (bs == 0 || sr == 15 || h[3] >> 4 >= 11 || ((h[3] >> 1) & 7) == 3 || (h[3] & 1) != 0) return 0;
        int i = 4;
        int lead = BitOperations.LeadingZeroCount((uint)(byte)~h[4]) - 24;
        if (lead == 1 || lead > 7) return 0;
        i += lead == 0 ? 1 : lead;
        if (i + 3 > h.Length) return 0;
        for (int k = 5; k < i; k++)
            if ((h[k] & 0xC0) != 0x80) return 0;
        block = bs switch
        {
            1 => 192,
            >= 2 and <= 5 => 576 << (bs - 2),
            6 => h[i] + 1,
            7 => ((h[i] << 8) | h[i + 1]) + 1,
            _ => 256 << (bs - 8),
        };
        i += bs == 6 ? 1 : bs == 7 ? 2 : 0;
        i += sr == 12 ? 1 : sr is 13 or 14 ? 2 : 0;
        if (i >= h.Length) return 0;
        byte crc = 0;
        for (int k = 0; k < i; k++) crc = Crc8Table[crc ^ h[k]];
        return crc == h[i] ? i + 1 : 0;
    }

    private static readonly byte[] Crc8Table = BuildCrc8();
    private static readonly ushort[] Crc16Table = BuildCrc16();

    private static ushort Crc16(ushort crc, byte b) => (ushort)((crc << 8) ^ Crc16Table[(crc >> 8) ^ b]);

    private static byte[] BuildCrc8()
    {
        var t = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            int c = i;
            for (int k = 0; k < 8; k++) c = (c & 0x80) != 0 ? (c << 1) ^ 0x07 : c << 1;
            t[i] = (byte)c;
        }
        return t;
    }

    private static ushort[] BuildCrc16()
    {
        var t = new ushort[256];
        for (int i = 0; i < 256; i++)
        {
            int c = i << 8;
            for (int k = 0; k < 8; k++) c = (c & 0x8000) != 0 ? (c << 1) ^ 0x8005 : c << 1;
            t[i] = (ushort)c;
        }
        return t;
    }

    // ---------- OGG ----------

    private static Hit? Ogg(Src s, long at)
    {
        var first = s.Span(at + 27 + s[at + 26], 8);
        string ext = first.StartsWith("OpusHead"u8) ? "opus" : first.Length > 6 && first[0] == 0x80 && first[1..7].SequenceEqual("theora"u8) ? "ogv" : "ogg";
        var open = new HashSet<uint>();
        long p = at;
        int pages = 0;
        while (s.Is(p, "OggS"u8) && s[p + 4] == 0)
        {
            int type = s[p + 5], n = s[p + 26];
            uint serial = s.U32(p + 14, true);
            if ((type & 2) != 0) open.Add(serial);
            else if (!open.Contains(serial)) break;
            if ((type & 4) != 0) open.Remove(serial);
            long body = 0;
            foreach (var b in s.Span(p + 27, n)) body += b;
            p += 27 + n + body;
            pages++;
            if (p > s.Length) return Cut(s, at, ext);
            if (open.Count == 0 || p - at > (4L << 30)) break;
        }
        return pages < 2 ? null : new Hit(p - at, ext, open.Count == 0);
    }

    // ---------- ASF: WMV, WMA ----------

    private static readonly byte[] AsfHeader = [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];
    private static readonly byte[] AsfData = [0x36, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];
    private static readonly byte[] AsfFileProps = [0xA1, 0xDC, 0xAB, 0x8C, 0x47, 0xA9, 0xCF, 0x11, 0x8E, 0xE4, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65];
    private static readonly byte[] AsfStreamProps = [0x91, 0x07, 0xDC, 0xB7, 0xB7, 0xA9, 0xCF, 0x11, 0x8E, 0xE6, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65];
    private static readonly byte[] AsfVideo = [0xC0, 0xEF, 0x19, 0xBC, 0x4D, 0x5B, 0xCF, 0x11, 0xA8, 0xFD, 0x00, 0x80, 0x5F, 0x5C, 0x44, 0x2B];

    private static Hit? Asf(Src s, long at)
    {
        long hsize = (long)s.U64(at + 16, true);
        uint n = s.U32(at + 24, true);
        if (hsize is < 30 or > (16 << 20) || n > 1000) return null;
        long p = at + 30, fileSize = 0;
        bool video = false;
        for (int i = 0; i < n; i++)
        {
            long size = (long)s.U64(p + 16, true);
            if (size < 24 || p + size > at + hsize) return null;
            if (s.Is(p, AsfFileProps) && (s[p + 88] & 1) == 0) fileSize = (long)s.U64(p + 40, true);
            video |= s.Is(p, AsfStreamProps) && s.Is(p + 24, AsfVideo);
            p += size;
        }
        string ext = video ? "wmv" : "wma";
        long end;
        if (fileSize >= hsize && fileSize < (64L << 30)) end = at + fileSize;
        else if (s.Is(at + hsize, AsfData)) end = at + hsize + (long)s.U64(at + hsize + 16, true);
        else return null;
        return end <= s.Length ? new Hit(end - at, ext, true) : Cut(s, at, ext);
    }

    // ---------- MPEG-TS, M2TS ----------

    private static Hit? Ts(Src s, long at)
    {
        int step = s[at] == 0x47 && s[at + 188] == 0x47 ? 188 : 192, sync = step == 188 ? 0 : 4;
        long p = at, packets = 0;
        while (s.Has(p, step) && s[p + sync] == 0x47 && p - at < (64L << 30))
        {
            p += step;
            packets++;
        }
        return packets < 50 ? null : new Hit(p - at, step == 188 ? "ts" : "mts", true);
    }

    // ---------- MIDI ----------

    private static Hit? Midi(Src s, long at)
    {
        int tracks = (int)s.U16(at + 10);
        if (s.U32(at + 4) != 6 || s.U16(at + 8) > 2 || tracks is 0 or > 1000) return null;
        long p = at + 14;
        for (int i = 0; i < tracks; i++)
        {
            if (!s.Has(p, 8)) return Cut(s, at, "mid");
            if (!s.Is(p, "MTrk"u8)) return i > 0 ? new Hit(p - at, "mid", false) : null;
            p += 8 + s.U32(p + 4);
        }
        return p <= s.Length ? new Hit(p - at, "mid", true) : Cut(s, at, "mid");
    }
}
