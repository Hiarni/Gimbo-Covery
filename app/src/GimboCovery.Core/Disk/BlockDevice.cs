using System.Buffers;
using Microsoft.Win32.SafeHandles;

namespace GimboCovery.Core.Disk;

/// <summary>Ein Stück eines Geräts in Bytes; Offset &lt; 0 = Loch (liest Nullen, z. B. dünn belegte NTFS-Dateien).</summary>
public readonly record struct Extent(long Offset, long Length)
{
    public bool Sparse => Offset < 0;
}

/// <summary>Nur lesend, thread-sicher. Unlesbare Sektoren kommen als Nullen und werden gezählt, damit eine sterbende Platte die Suche nicht abbricht.</summary>
public abstract class BlockDevice : IDisposable
{
    private long _bad;

    public string Name { get; init; } = "";
    public abstract long Length { get; }

    public virtual long BadBytes => Interlocked.Read(ref _bad);
    protected internal void AddBad(long n)
    {
        Interlocked.Add(ref _bad, n);
        BadHere += n;
    }

    /// <summary>Unlesbares, das dieser Thread gezählt hat: Vorschau und Retten lesen gleichzeitig vom selben Gerät.</summary>
    [ThreadStatic] internal static long BadHere;

    /// <summary>Bricht Leseversuche auf defekten Flächen ab, die sonst Minuten dauern; der laufende Vorgang setzt es und nimmt es wieder zurück.</summary>
    public virtual CancellationToken Cancel { get; set; }

    /// <summary>Liest ab <paramref name="offset"/>; hinter dem Ende weniger (0 = Ende).</summary>
    public abstract int ReadAt(long offset, Span<byte> dest);

    public byte[] Read(long offset, int count)
    {
        var b = new byte[count];
        int n = ReadAt(offset, b);
        return n == count ? b : b[..n];
    }

    public BlockDevice Slice(long offset, long length) => new SliceDevice(this, offset, length) { Name = Name };

    public Stream Open(IReadOnlyList<Extent> extents, long length) => new ExtentStream(this, extents, length);

    public virtual void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>Abbilddatei oder Rohgerät (\\.\E:, \\.\PhysicalDrive1). Geräte lesen nur ganze Sektoren, darum wird ausgerichtet.</summary>
public sealed class FileDevice : BlockDevice
{
    private readonly SafeFileHandle _h;
    private readonly int _align;

    public override long Length { get; }
    public bool IsDevice { get; }
    public int SectorSize => _align == 1 ? 512 : _align;

    private FileDevice(SafeFileHandle h, long length, int align, bool device)
    {
        (_h, Length, _align, IsDevice) = (h, length, align, device);
    }

    public static bool IsDevicePath(string path) => path.StartsWith(@"\\.\", StringComparison.Ordinal);

    /// <summary>Öffnet nur lesend; Geräte brauchen Administratorrechte (sonst UnauthorizedAccessException).</summary>
    public static FileDevice Open(string path) => Open(path, 1);

    /// <summary><paramref name="fileAlign"/> &gt; 1 liest auch eine Datei in ganzen Sektoren wie ein Gerät (für Tests).</summary>
    internal static FileDevice Open(string path, int fileAlign)
    {
        bool device = IsDevicePath(path);
        var h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            if (!device) return new FileDevice(h, RandomAccess.GetLength(h), fileAlign, false) { Name = path };
            long len = Native.DeviceLength(h);
            int sector = Native.SectorSize(h);
            return new FileDevice(h, len, sector is 512 or 1024 or 2048 or 4096 ? sector : 512, true) { Name = path };
        }
        catch
        {
            h.Dispose();
            throw;
        }
    }

    public override int ReadAt(long offset, Span<byte> dest)
    {
        if (offset < 0 || offset >= Length || dest.IsEmpty) return 0;
        int want = (int)Math.Min(dest.Length, Length - offset);
        if (_align == 1)
        {
            Robust(offset, dest[..want]);
            return want;
        }
        long start = offset / _align * _align;
        long end = Math.Min(Length, (offset + want + _align - 1) / _align * _align);
        int size = (int)(end - start);
        var buf = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            Robust(start, buf.AsSpan(0, size));
            buf.AsSpan((int)(offset - start), want).CopyTo(dest);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buf);
        }
        return want;
    }

    // shortcut: bei einem Lesefehler Sektor für Sektor nochmal; auf großen defekten Flächen langsam, dann Lücken überspringen wie ddrescue
    private void Robust(long pos, Span<byte> span)
    {
        try
        {
            Fill(pos, span);
        }
        catch (IOException ex) when (!Gone(ex))
        {
            int step = Math.Max(512, _align);
            for (int i = 0; i < span.Length; i += step)
            {
                Cancel.ThrowIfCancellationRequested();
                var s = span.Slice(i, Math.Min(step, span.Length - i));
                try
                {
                    Fill(pos + i, s);
                }
                catch (IOException inner) when (!Gone(inner))
                {
                    s.Clear();
                    AddBad(s.Length);
                }
            }
        }
    }

    /// <summary>Abgezogen, ausgeworfen oder nicht bereit: kein defekter Sektor, sondern Abbruch.</summary>
    internal static bool Gone(IOException ex) => (ex.HResult & 0xFFFF0000) == 0x80070000 && (ex.HResult & 0xFFFF) is 21 or 433 or 1006 or 1110 or 1112 or 1167 or 1617;

    private void Fill(long pos, Span<byte> span)
    {
        int done = 0;
        while (done < span.Length)
        {
            int n = RandomAccess.Read(_h, span[done..], pos + done);
            if (n <= 0)
            {
                span[done..].Clear();
                return;
            }
            done += n;
        }
    }

    public override void Dispose()
    {
        _h.Dispose();
        base.Dispose();
    }
}

/// <summary>Schließt das Gerät darunter nur mit <paramref name="owns"/>.</summary>
public sealed class SliceDevice(BlockDevice inner, long start, long length, bool owns = false) : BlockDevice
{
    public long Start { get; } = start;
    public override long Length { get; } = Math.Max(0, Math.Min(length, inner.Length - start));

    /// <summary>Unlesbares zählt das Gerät darunter.</summary>
    public override long BadBytes => inner.BadBytes;
    public override CancellationToken Cancel { get => inner.Cancel; set => inner.Cancel = value; }

    public override int ReadAt(long offset, Span<byte> dest)
    {
        if (offset < 0 || offset >= Length) return 0;
        int want = (int)Math.Min(dest.Length, Length - offset);
        return inner.ReadAt(Start + offset, dest[..want]);
    }

    public override void Dispose()
    {
        if (owns) inner.Dispose();
        base.Dispose();
    }
}

public sealed class MemoryDevice(byte[] data) : BlockDevice
{
    public byte[] Data { get; } = data;
    public override long Length => Data.Length;

    public override int ReadAt(long offset, Span<byte> dest)
    {
        if (offset < 0 || offset >= Data.Length) return 0;
        int n = (int)Math.Min(dest.Length, Data.Length - offset);
        Data.AsSpan((int)offset, n).CopyTo(dest);
        return n;
    }
}

/// <summary>Liest eine Datei aus ihren Stücken; fehlt am Ende etwas, kommen Nullen bis zur Dateigröße.</summary>
public sealed class ExtentStream : Stream
{
    private readonly BlockDevice _dev;
    private readonly Extent[] _ext;
    private readonly long[] _starts;
    private long _pos;

    public ExtentStream(BlockDevice dev, IReadOnlyList<Extent> extents, long length)
    {
        _dev = dev;
        _ext = [.. extents];
        _starts = new long[_ext.Length];
        long s = 0;
        for (int i = 0; i < _ext.Length; i++)
        {
            _starts[i] = s;
            s += _ext[i].Length;
        }
        Length = length;
    }

    /// <summary>Beim Lesen dieser Datei als unlesbar gezählt.</summary>
    public long BadBytes { get; private set; }

    public override long Length { get; }
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;

    public override long Position
    {
        get => _pos;
        set => _pos = Math.Max(0, value);
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (_pos >= Length || buffer.IsEmpty) return 0;
        int want = (int)Math.Min(buffer.Length, Length - _pos);
        int done = 0;
        while (done < want)
        {
            long p = _pos + done;
            int i = Array.BinarySearch(_starts, p);
            if (i < 0) i = ~i - 1;
            var chunk = buffer.Slice(done, want - done);
            if (i < 0 || i >= _ext.Length || p >= _starts[i] + _ext[i].Length)
            {
                chunk.Clear(); // hinter den bekannten Stücken
                done = want;
                break;
            }
            long inExt = p - _starts[i];
            int n = (int)Math.Min(chunk.Length, _ext[i].Length - inExt);
            if (_ext[i].Sparse) chunk[..n].Clear();
            else
            {
                long bad = BlockDevice.BadHere;
                int got = _dev.ReadAt(_ext[i].Offset + inExt, chunk[..n]);
                BadBytes += BlockDevice.BadHere - bad;
                if (got < n) chunk[got..n].Clear();
            }
            done += n;
        }
        _pos += done;
        return done;
    }

    public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _pos + offset,
        _ => Length + offset,
    };

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
