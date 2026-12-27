using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;

namespace GimboCovery.Core.Fs.Fat;

internal static class FatCommon
{
    /// <summary>DOS-Datum (hohes Wort) und -Zeit (niedriges Wort); null, wenn unsinnig.</summary>
    public static DateTime? DosTime(ushort date, ushort time)
    {
        int day = date & 31, month = (date >> 5) & 15, year = 1980 + (date >> 9);
        int sec = (time & 31) * 2, min = (time >> 5) & 63, hour = time >> 11;
        if (day == 0 || month is 0 or > 12 || hour > 23 || min > 59 || sec > 59 || day > DateTime.DaysInMonth(year, month)) return null;
        return new DateTime(year, month, day, hour, min, sec, DateTimeKind.Local);
    }

    public static string Join(string folder, string name) => folder.Length == 0 ? name : folder + "\\" + name;

    public static List<Extent> Extents(IReadOnlyList<uint> clusters, Func<uint, long> offset, long clusterSize)
    {
        var list = new List<Extent>();
        for (int i = 0; i < clusters.Count; i++)
        {
            long off = offset(clusters[i]);
            if (list.Count > 0 && clusters[i] == clusters[i - 1] + 1)
                list[^1] = list[^1] with { Length = list[^1].Length + clusterSize };
            else list.Add(new Extent(off, clusterSize));
        }
        return list;
    }

    /// <summary>Wie viele der angenommenen Cluster heute belegt sind; fehlende (hinter dem Ende) zählen als belegt. Nicht <paramref name="sure"/>: Lage oder Belegung ist geraten.</summary>
    public static Chance ChanceOf(IReadOnlyList<uint> clusters, long needed, Func<uint, bool> used, bool sure = true)
    {
        if (needed == 0 || !sure) return Chance.Unknown;
        long busy = needed - clusters.Count + clusters.Count(used);
        return busy == 0 ? Chance.Good : busy >= needed ? Chance.Poor : Chance.Partial;
    }

    /// <summary>Beginnt so eine Datei mit dieser Endung? false auch bei Arten ohne feste Kennung.</summary>
    public static bool Fits(string ext, ReadOnlySpan<byte> d)
    {
        if (d.Length < 12) return false;
        return ext switch
        {
            "jpg" or "jpeg" => d.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
            "png" => d[1..].StartsWith("PNG\r\n"u8),
            "gif" => d.StartsWith("GIF8"u8),
            "bmp" => d.StartsWith("BM"u8),
            "tif" or "tiff" or "dng" or "nef" or "cr2" or "arw" => d.StartsWith("II*\0"u8) || d.StartsWith("MM\0*"u8),
            "mp4" or "m4v" or "m4a" or "mov" or "3gp" or "heic" or "cr3" => d[4..].StartsWith("ftyp"u8) || d[4..].StartsWith("moov"u8) || d[4..].StartsWith("wide"u8),
            "avi" or "wav" or "webp" => d.StartsWith("RIFF"u8),
            "mkv" or "webm" => d.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]),
            "mp3" => d.StartsWith("ID3"u8) || d[0] == 0xFF && (d[1] & 0xE6) == 0xE2,
            "flac" => d.StartsWith("fLaC"u8),
            "ogg" or "opus" => d.StartsWith("OggS"u8),
            "pdf" => d.StartsWith("%PDF"u8),
            "zip" or "docx" or "xlsx" or "pptx" or "odt" or "ods" or "odp" or "epub" or "apk" => d.StartsWith("PK\x03\x04"u8),
            "doc" or "xls" or "ppt" => d.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0]),
            "rar" => d.StartsWith("Rar!"u8),
            "7z" => d.StartsWith("7z"u8),
            "exe" or "dll" => d.StartsWith("MZ"u8),
            _ => false,
        };
    }

    /// <summary>Freie Cluster 2 … count+1 als Byte-Bereiche.</summary>
    public static List<Extent> FreeRuns(uint count, Func<uint, bool> free, Func<uint, long> offset, long clusterSize)
    {
        var list = new List<Extent>();
        for (uint c = 2; c < count + 2; c++)
        {
            if (!free(c)) continue;
            if (list.Count > 0 && list[^1].Offset + list[^1].Length == offset(c))
                list[^1] = list[^1] with { Length = list[^1].Length + clusterSize };
            else list.Add(new Extent(offset(c), clusterSize));
        }
        return list;
    }
}
