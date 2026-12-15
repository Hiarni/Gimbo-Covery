using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;

namespace GimboCovery.Core.Fs.Fat;

/// <summary>Was FAT und exFAT teilen: DOS-Zeiten, Cluster zu Bereichen, Chance.</summary>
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

    /// <summary>Clusterliste zu zusammenhängenden Byte-Bereichen.</summary>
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

    /// <summary>Wie viele der angenommenen Cluster heute belegt sind; fehlende (hinter dem Ende) zählen als belegt.</summary>
    public static Chance ChanceOf(IReadOnlyList<uint> clusters, long needed, Func<uint, bool> used)
    {
        if (needed == 0) return Chance.Unknown;
        long busy = needed - clusters.Count + clusters.Count(used);
        return busy == 0 ? Chance.Good : busy >= needed ? Chance.Poor : Chance.Partial;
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
