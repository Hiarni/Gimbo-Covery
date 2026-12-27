using System.Buffers.Binary;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.Core.Carve;

/// <summary>
/// Size ab Dateianfang; Complete = Struktur bis zum Ende stimmig. Proven = so weit ist sie wirklich belegt (sonst alles, bei Unvollständigem nichts),
/// dahinter steht nur eine Längenangabe. Open = Ende unbekannt, Size ist die Obergrenze. Parts = Stellen, an denen eigene Bilder der Datei beginnen.
/// </summary>
internal sealed record Hit(long Size, string Ext, bool Complete, DateTime? Modified = null, long? Proven = null, bool Open = false, HashSet<long>? Parts = null)
{
    public long Skip => Proven ?? (Complete ? Size : 0);
}

/// <summary>Tiefensuche: Signatur am Sektoranfang, Länge aus der Formatstruktur. Findet nur zusammenhängend gespeicherte Dateien.</summary>
public static partial class Carver
{
    private const int Chunk = 4 << 20;
    private const int Head = 1024;

    /// <summary><paramref name="ranges"/> begrenzt die Suche, z. B. auf den freien Platz.</summary>
    public static void Scan(BlockDevice dev, ScanContext ctx, IReadOnlyList<Extent>? ranges = null)
    {
        var src = new Src(dev, ctx.Token);
        var list = ranges ?? [new Extent(0, dev.Length)];
        long total = Math.Max(1, list.Sum(r => Math.Max(0, Math.Min(r.Offset + r.Length, dev.Length) - r.Offset)));
        long done = 0;
        int number = 0;
        var buf = new byte[Chunk + Head];
        // Funde, deren Länge erst der weitere Suchlauf bestätigt
        var waiting = new List<(long At, Hit Hit, int Number)>();
        foreach (var r in list)
        {
            long end = Math.Min(r.Offset + r.Length, dev.Length);
            long pos = (Math.Max(0, r.Offset) + 511) / 512 * 512;
            long reached = pos, zeros = -1;
            try
            {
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
                        if (waiting.Exists(w => w.Hit.Parts?.Contains(at - w.At) == true)) continue;
                        var hit = probe(src, at);
                        if (hit is null || hit.Size < MinSize(hit.Ext)) continue;
                        reached = at;
                        Settle(at, hit.Complete && (!Weak(probe) || hit.Size >= 64 << 10));
                        if (hit.Open || hit.Complete && hit.Skip < hit.Size) waiting.Add((at, hit, ++number));
                        else Report(dev, ctx, at, hit, ++number);
                        // nur über Belegtes springen: eine bloße Längenangabe könnte über echte Dateien hinwegführen
                        if (hit.Skip <= 0) continue;
                        long after = (at + hit.Skip + 511) / 512 * 512;
                        if (after >= pos + len)
                        {
                            next = after;
                            break;
                        }
                        i = (int)(after - pos) - 512;
                    }
                    // hinter einer Datei ohne bekanntes Ende nur noch leerer Platz: dort hört sie auf
                    if (next != pos + len || !waiting.Exists(w => w.Hit.Open) || !Blank(buf.AsSpan(0, Math.Min(len, got)))) zeros = -1;
                    else
                    {
                        if (zeros < 0) zeros = pos;
                        if (next - zeros >= EmptyRun) Close(zeros);
                    }
                    done += Math.Min(next, end) - pos;
                    pos = reached = next;
                    ctx.Report((double)done / total, L.T("Tiefensuche", "Deep scan"));
                }
                reached = end;
            }
            finally
            {
                // auch bei Abbruch oder abgezogenem Laufwerk: was schon gefunden ist, bleibt
                foreach (var (at, hit, n) in waiting)
                {
                    if (hit.Open) Report(dev, ctx, at, hit with { Size = Math.Min(hit.Size, Math.Max(512, reached - at)) }, n);
                    else Report(dev, ctx, at, hit with { Complete = at + hit.Size <= reached }, n);
                }
                waiting.Clear();
            }
        }
        ctx.Report(1, L.T("Tiefensuche", "Deep scan"));

        // Wartende melden, deren Ende erreicht ist; beginnt in ihnen sicher eine andere Datei, sind sie dort überschrieben bzw. zu Ende
        void Settle(long at, bool certain)
        {
            foreach (var (a, h, n) in waiting)
            {
                if (!h.Open && a + h.Size <= at) Report(dev, ctx, a, h, n);
                else if (certain && (h.Open || Foreign(at, a))) Report(dev, ctx, a, h.Open ? h with { Size = Math.Min(h.Size, at - a) } : h with { Complete = false }, n);
            }
            waiting.RemoveAll(w => certain && (w.Hit.Open || Foreign(at, w.At)) || !w.Hit.Open && w.At + w.Hit.Size <= at);
        }

        // shortcut: fremde Dateien beginnen an einer Clustergrenze, üblich sind 4 KB; Bilder in einer Datenbank oder PDF meist nicht.
        // Bei kleineren Clustern bleibt manche überschriebene Datei „Gut“, das Foto darin wird trotzdem gefunden
        static bool Foreign(long at, long outer) => (at - outer) % 4096 == 0;

        void Close(long at)
        {
            foreach (var (a, h, n) in waiting.Where(w => w.Hit.Open)) Report(dev, ctx, a, h with { Size = Math.Min(h.Size, Math.Max(512, at - a)) }, n);
            waiting.RemoveAll(w => w.Hit.Open);
        }
    }

    /// <summary>Liegt bei <paramref name="at"/> eine unversehrte Datei von genau dieser Größe?</summary>
    internal static bool IsWhole(BlockDevice dev, long at, long size, CancellationToken ct)
    {
        var src = new Src(dev, ct);
        return Match(src.Span(at, Head)) is { } probe && probe(src, at) is { Complete: true } hit && hit.Size == size;
    }

    private const long EmptyRun = 64L << 20;

    /// <summary>Leerer Platz: Nullen, auf manchen Speicherkarten 0xFF.</summary>
    private static bool Blank(ReadOnlySpan<byte> d) => !d.ContainsAnyExcept((byte)0) || !d.ContainsAnyExcept((byte)0xFF);

    /// <summary>Kennungen von zwei Bytes, die in gepackten Daten auch zufällig vorkommen.</summary>
    private static bool Weak(Probe p) => p == Bmp || p == Mp3;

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

    /// <summary>Nur billige Prüfungen am Sektoranfang; die Länge bestimmt danach die Probe.</summary>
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

    /// <summary>Ende unbekannt oder hinter dem Gerät: höchstens bis dorthin, der Suchlauf grenzt es ein.</summary>
    private static Hit Cut(Src s, long at, string ext, DateTime? mod = null) => new(Math.Min(s.Length - at, 64L << 30), ext, false, mod, Open: true);

    private static bool Ascii4(ReadOnlySpan<byte> t)
    {
        if (t.Length < 4) return false;
        foreach (var b in t[..4])
            if (b is < 0x20 or > 0x7E) return false;
        return true;
    }

    private static DateTime? Plausible(DateTime d) => d.Year >= 1990 && d <= DateTime.Now.AddDays(2) ? d : null;
}

/// <summary>Kleiner Lesepuffer, damit viele kleine Zugriffe billig bleiben.</summary>
internal sealed class Src(BlockDevice dev, CancellationToken ct = default)
{
    private readonly byte[] _buf = new byte[1 << 16];
    private long _at = -1;
    private int _len;

    public long Length => dev.Length;

    public bool Has(long p, long n) => p >= 0 && n >= 0 && p + n <= Length;

    private void Load(long p, int n)
    {
        if (_at >= 0 && p >= _at && p + n <= _at + _len) return;
        ct.ThrowIfCancellationRequested();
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
            // erst den Rest im Puffer: sonst lädt jeder Treffer (jedes FF in einem JPEG) 64 KB neu
            long have = _at >= 0 && from >= _at ? Math.Min(_at + _len, limit) - from : 0;
            var s = have >= pat.Length ? _buf.AsSpan((int)(from - _at), (int)have) : Span(from, (int)Math.Min(_buf.Length, limit - from));
            if (s.Length < pat.Length) return -1;
            int i = s.IndexOf(pat);
            if (i >= 0) return from + i;
            from += s.Length - pat.Length + 1;
        }
        return -1;
    }
}
