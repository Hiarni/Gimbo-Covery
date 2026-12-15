using System.Buffers.Binary;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Carve;

/// <summary>Ergebnis einer Längenbestimmung: Größe ab Dateianfang, Endung, Struktur bis zum Ende stimmig.</summary>
internal sealed record Hit(long Size, string Ext, bool Complete, DateTime? Modified = null);

/// <summary>
/// Tiefensuche: erkennt Dateien an ihrer Signatur am Anfang eines Sektors und bestimmt die Länge, indem sie die
/// Struktur des Formats abläuft. Findet nur zusammenhängend gespeicherte Dateien (das ist bei Karten und Sticks die Regel).
/// </summary>
public static partial class Carver
{
    private const int Chunk = 4 << 20;
    private const int Head = 1024;

    /// <summary>Durchsucht das Gerät (oder nur <paramref name="ranges"/>, z. B. den freien Platz) und meldet Funde an <paramref name="ctx"/>.</summary>
    public static void Scan(BlockDevice dev, ScanContext ctx, IReadOnlyList<Extent>? ranges = null)
    {
        var src = new Src(dev);
        var list = ranges ?? [new Extent(0, dev.Length)];
        long total = Math.Max(1, list.Sum(r => Math.Max(0, Math.Min(r.Offset + r.Length, dev.Length) - r.Offset)));
        long done = 0;
        int number = 0;
        var buf = new byte[Chunk + Head];
        foreach (var r in list)
        {
            long end = Math.Min(r.Offset + r.Length, dev.Length);
            long pos = (Math.Max(0, r.Offset) + 511) / 512 * 512;
            while (pos < end)
            {
                ctx.Token.ThrowIfCancellationRequested();
                int len = (int)Math.Min(Chunk, end - pos);
                int got = dev.ReadAt(pos, buf.AsSpan(0, len + Head));
                long next = pos + len;
                for (int i = 0; i < Math.Min(len, got); i += 512)
                {
                    var probe = Match(buf.AsSpan(i, Math.Min(Head, got - i)));
                    if (probe is null) continue;
                    long at = pos + i;
                    var hit = probe(src, at);
                    if (hit is null || hit.Size < MinSize(hit.Ext)) continue;
                    Report(dev, ctx, at, hit, ++number);
                    // nur über vollständige Funde springen: eine unbekannte Länge (MP4 mit Größe 0) reicht sonst bis zum Laufwerksende
                    if (!hit.Complete) continue;
                    long after = (at + hit.Size + 511) / 512 * 512;
                    if (after >= pos + len)
                    {
                        next = after;
                        break;
                    }
                    i = (int)(after - pos) - 512;
                }
                done += Math.Min(next, end) - pos;
                pos = next;
                ctx.Report((double)done / total, L.T("Tiefensuche", "Deep scan"));
            }
        }
        ctx.Report(1, L.T("Tiefensuche", "Deep scan"));
    }

    private static void Report(BlockDevice dev, ScanContext ctx, long at, Hit hit, int number)
    {
        long size = hit.Size;
        var kind = FileTypes.KindOf(hit.Ext);
        string label = kind switch
        {
            FileKind.Photo => L.T("Foto", "Photo"),
            FileKind.Video => "Video",
            FileKind.Music => L.T("Musik", "Music"),
            FileKind.Document => L.T("Dokument", "Document"),
            FileKind.Archive => L.T("Archiv", "Archive"),
            _ => L.T("Datei", "File"),
        };
        ctx.Add(new FoundFile
        {
            Name = $"{label}_{number:000000}.{hit.Ext}",
            Size = size,
            Origin = Origin.DeepScan,
            Modified = hit.Modified,
            Chance = hit.Complete ? Chance.Good : size < 16 * 1024 ? Chance.Poor : Chance.Partial,
            Open = () => dev.Open([new Extent(at, size)], size),
        });
    }

    // Kleine Bilder sind fast immer eingebettete Symbole oder Vorschaubilder aus Programmen, keine eigenen Fotos
    private static long MinSize(string ext) => ext switch
    {
        "jpg" or "bmp" => 2048,
        "png" or "gif" => 1024,
        _ => 512,
    };

    private delegate Hit? Probe(Src s, long at);

    /// <summary>Welches Format beginnt hier? Nur billige Prüfungen auf dem Sektoranfang; die Länge bestimmt danach die Probe.</summary>
    private static Probe? Match(ReadOnlySpan<byte> h)
    {
        if (h.Length < 32) return null;
        // MPEG-TS bzw. M2TS (Camcorder): Sync-Byte alle 188 bzw. 192 Bytes
        if (h.Length >= 400 && h[0] == 0x47 && h[188] == 0x47 && h[376] == 0x47) return Ts;
        if (h.Length >= 400 && h[4] == 0x47 && h[196] == 0x47 && h[388] == 0x47) return Ts;
        if (h[4..8].SequenceEqual("ftyp"u8) && BinaryPrimitives.ReadUInt32BigEndian(h) is >= 16 and <= 1024) return Bmff;
        switch (h[0])
        {
            case 0xFF:
                if (h[1] == 0xD8 && h[2] == 0xFF) return Jpeg;
                if (Mp3Frame(h, 0) > 0) return Mp3;
                break;
            case 0x89 when h[..8].SequenceEqual(PngSig) && h[12..16].SequenceEqual("IHDR"u8):
                return Png;
            case (byte)'G' when h[..6].SequenceEqual("GIF87a"u8) || h[..6].SequenceEqual("GIF89a"u8):
                return Gif;
            case (byte)'B' when h[1] == (byte)'M':
                return Bmp;
            case (byte)'I' when h[..4].SequenceEqual("II*\0"u8) || h[..4].SequenceEqual("IIRO"u8):
            case (byte)'M' when h[..4].SequenceEqual("MM\0*"u8):
                return Tiff;
            case (byte)'I' when h[..3].SequenceEqual("ID3"u8):
                return Mp3;
            case (byte)'M' when h[..4].SequenceEqual("MThd"u8):
                return Midi;
            case (byte)'R' when h[..4].SequenceEqual("RIFF"u8):
                return Riff;
            case (byte)'R' when h[..6].SequenceEqual("Rar!\x1A\x07"u8):
                return Rar;
            case 0x1A when h[..4].SequenceEqual(new byte[] { 0x1A, 0x45, 0xDF, 0xA3 }):
                return Ebml;
            case (byte)'f' when h[..4].SequenceEqual("fLaC"u8):
                return Flac;
            case (byte)'O' when h[..4].SequenceEqual("OggS"u8) && h[4] == 0 && (h[5] & 2) != 0:
                return Ogg;
            case (byte)'%' when h[..5].SequenceEqual("%PDF-"u8):
                return Pdf;
            case (byte)'P' when h[..4].SequenceEqual("PK\x03\x04"u8):
                return Zip;
            case (byte)'7' when h[..6].SequenceEqual(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C }):
                return SevenZip;
            case (byte)'8' when h[..4].SequenceEqual("8BPS"u8):
                return Psd;
            case (byte)'S' when h[..16].SequenceEqual("SQLite format 3\0"u8):
                return Sqlite;
            case 0x30 when h[..16].SequenceEqual(AsfHeader):
                return Asf;
            case 0xD0 when h[..8].SequenceEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }):
                return Ole;
        }
        return null;
    }

    /// <summary>Bis zum Ende des Geräts abgeschnitten: alles bis dorthin gehört zur Datei.</summary>
    private static Hit Cut(Src s, long at, string ext, DateTime? mod = null) => new(s.Length - at, ext, false, mod);

    private static bool Ascii4(ReadOnlySpan<byte> t)
    {
        if (t.Length < 4) return false;
        foreach (var b in t[..4])
            if (b is < 0x20 or > 0x7E) return false;
        return true;
    }

    private static DateTime? Plausible(DateTime d) => d.Year >= 1990 && d <= DateTime.Now.AddDays(2) ? d : null;
}

/// <summary>Liest für die Längenbestimmung mit einem kleinen Puffer, damit viele kleine Zugriffe billig bleiben.</summary>
internal sealed class Src(BlockDevice dev)
{
    private readonly byte[] _buf = new byte[1 << 16];
    private long _at = -1;
    private int _len;

    public long Length => dev.Length;

    public bool Has(long p, long n) => p >= 0 && n >= 0 && p + n <= Length;

    private void Load(long p, int n)
    {
        if (_at >= 0 && p >= _at && p + n <= _at + _len) return;
        _at = p;
        _len = dev.ReadAt(p, _buf);
    }

    /// <summary>Byte an Stelle p, -1 hinter dem Ende.</summary>
    public int this[long p]
    {
        get
        {
            if (p < 0 || p >= Length) return -1;
            Load(p, 1);
            return p - _at < _len ? _buf[p - _at] : -1;
        }
    }

    /// <summary>Höchstens 64 KB ab p; am Ende kürzer.</summary>
    public ReadOnlySpan<byte> Span(long p, int n)
    {
        if (p < 0 || p >= Length || n <= 0) return default;
        n = (int)Math.Min(Math.Min(n, _buf.Length), Length - p);
        Load(p, n);
        int off = (int)(p - _at);
        return _buf.AsSpan(off, Math.Max(0, Math.Min(n, _len - off)));
    }

    public uint U16(long p, bool le = false)
    {
        var s = Span(p, 2);
        return s.Length < 2 ? 0u : le ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
    }

    public uint U32(long p, bool le = false)
    {
        var s = Span(p, 4);
        return s.Length < 4 ? 0u : le ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
    }

    public ulong U64(long p, bool le = false)
    {
        var s = Span(p, 8);
        return s.Length < 8 ? 0ul : le ? BinaryPrimitives.ReadUInt64LittleEndian(s) : BinaryPrimitives.ReadUInt64BigEndian(s);
    }

    public bool Is(long p, ReadOnlySpan<byte> what) => Span(p, what.Length).SequenceEqual(what);

    /// <summary>Erste Stelle von <paramref name="pat"/> in [from, limit), -1 wenn keine.</summary>
    public long Find(ReadOnlySpan<byte> pat, long from, long limit)
    {
        limit = Math.Min(limit, Length);
        while (from + pat.Length <= limit)
        {
            var s = Span(from, (int)Math.Min(_buf.Length, limit - from));
            if (s.Length < pat.Length) return -1;
            int i = s.IndexOf(pat);
            if (i >= 0) return from + i;
            from += s.Length - pat.Length + 1;
        }
        return -1;
    }
}
