using System.Buffers.Binary;
using System.Text;

namespace GimboCovery.Core.Disk;

public enum FsType
{
    Unknown,
    Ntfs,
    Fat12,
    Fat16,
    Fat32,
    ExFat,
}

/// <summary>Offset und Length in Bytes ab Datenträgeranfang.</summary>
public sealed record Partition(int Index, long Offset, long Length, string Kind, string Name = "");

public static class Partitions
{
    /// <summary>MBR (mit erweiterten Partitionen) oder GPT; leer ohne Tabelle.</summary>
    public static List<Partition> Read(BlockDevice disk) => Read(disk, disk is FileDevice { IsDevice: true } d ? d.SectorSize : 512);

    /// <summary>Der MBR zählt in Sektoren des Datenträgers (große USB-Platten: 4096 Byte).</summary>
    internal static List<Partition> Read(BlockDevice disk, int sector)
    {
        var mbr = disk.Read(0, 512);
        if (mbr.Length < 512 || mbr[510] != 0x55 || mbr[511] != 0xAA) return [];
        // Datenträger ohne Tabelle (USB-Stick als „Superfloppy“): Sektor 0 ist schon ein Bootsektor
        if (Detect(mbr) != FsType.Unknown) return [];
        var list = new List<Partition>();
        for (int i = 0; i < 4; i++)
        {
            var e = mbr.AsSpan(446 + i * 16, 16);
            byte type = e[4];
            long lba = BinaryPrimitives.ReadUInt32LittleEndian(e[8..]);
            long count = BinaryPrimitives.ReadUInt32LittleEndian(e[12..]);
            if (type == 0 || count == 0) continue;
            if (type == 0xEE) return Gpt(disk);
            if (type is 0x05 or 0x0F or 0x85) Extended(disk, lba * sector, sector, list);
            else list.Add(new Partition(list.Count + 1, lba * sector, count * sector, MbrKind(type)));
        }
        return list;
    }

    private static void Extended(BlockDevice disk, long baseOffset, long sector, List<Partition> list)
    {
        long ebr = baseOffset;
        for (int guard = 0; guard < 128; guard++)
        {
            var s = disk.Read(ebr, 512);
            if (s.Length < 512 || s[510] != 0x55 || s[511] != 0xAA) return;
            var e1 = s.AsSpan(446, 16);
            var e2 = s.AsSpan(462, 16);
            long count = BinaryPrimitives.ReadUInt32LittleEndian(e1[12..]);
            if (e1[4] != 0 && count > 0)
                list.Add(new Partition(list.Count + 1, ebr + BinaryPrimitives.ReadUInt32LittleEndian(e1[8..]) * sector, count * sector, MbrKind(e1[4])));
            long next = BinaryPrimitives.ReadUInt32LittleEndian(e2[8..]);
            if (e2[4] == 0 || next == 0) return;
            ebr = baseOffset + next * sector;
        }
    }

    private static List<Partition> Gpt(BlockDevice disk)
    {
        foreach (int sector in new[] { 512, 4096 })
        {
            var h = disk.Read(sector, 512);
            if (h.Length < 92 || Encoding.ASCII.GetString(h, 0, 8) != "EFI PART") continue;
            long entries = (long)BinaryPrimitives.ReadUInt64LittleEndian(h.AsSpan(72));
            int count = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(80)), 256);
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(84));
            if (size < 128 || size > 4096) continue;
            var table = disk.Read(entries * sector, count * size);
            var list = new List<Partition>();
            for (int i = 0; i + size <= table.Length; i += size)
            {
                var e = table.AsSpan(i, size);
                if (e[..16].IndexOfAnyExcept((byte)0) < 0) continue;
                long first = (long)BinaryPrimitives.ReadUInt64LittleEndian(e[32..]);
                long last = (long)BinaryPrimitives.ReadUInt64LittleEndian(e[40..]);
                if (last < first) continue;
                string name = Encoding.Unicode.GetString(e.Slice(56, 72)).TrimEnd('\0');
                list.Add(new Partition(list.Count + 1, first * sector, (last - first + 1) * sector, GptKind(new Guid(e[..16])), name));
            }
            return list;
        }
        return [];
    }

    private static string MbrKind(byte t) => t switch
    {
        0x07 => "NTFS/exFAT",
        0x0B or 0x0C => "FAT32",
        0x01 or 0x04 or 0x06 or 0x0E => "FAT",
        0x27 => Util.L.T("Wiederherstellung", "Recovery"),
        0x83 => "Linux",
        0xEF => "EFI",
        _ => $"0x{t:X2}",
    };

    private static string GptKind(Guid g) => g.ToString().ToUpperInvariant() switch
    {
        "EBD0A0A2-B9E5-4433-87C0-68B6B72699C7" => Util.L.T("Daten", "Data"),
        "C12A7328-F81F-11D2-BA4B-00A0C93EC93B" => "EFI",
        "E3C9E316-0B5C-4DB8-817D-F92DF00215AE" => "MSR",
        "DE94BBA4-06D1-4D40-A16A-BFD50179D6AC" => Util.L.T("Wiederherstellung", "Recovery"),
        "0FC63DAF-8483-4772-8E79-3D69D8477DE4" => "Linux",
        _ => g.ToString(),
    };

    public static FsType Detect(ReadOnlySpan<byte> boot)
    {
        if (boot.Length < 512) return FsType.Unknown;
        if (boot.Slice(3, 8).SequenceEqual("NTFS    "u8)) return FsType.Ntfs;
        if (boot.Slice(3, 8).SequenceEqual("EXFAT   "u8)) return FsType.ExFat;
        if (boot[510] != 0x55 || boot[511] != 0xAA) return FsType.Unknown;
        int bps = BinaryPrimitives.ReadUInt16LittleEndian(boot[11..]);
        int spc = boot[13];
        if (bps is not (512 or 1024 or 2048 or 4096) || spc == 0 || (spc & (spc - 1)) != 0) return FsType.Unknown;
        if (boot.Slice(82, 5).SequenceEqual("FAT32"u8)) return FsType.Fat32;
        if (boot.Slice(54, 5).SequenceEqual("FAT16"u8)) return FsType.Fat16;
        if (boot.Slice(54, 5).SequenceEqual("FAT12"u8)) return FsType.Fat12;
        // Kennung fehlt: nach Zahl der Cluster wie Microsoft (FAT-Spezifikation)
        int rootEntries = BinaryPrimitives.ReadUInt16LittleEndian(boot[17..]);
        long total = BinaryPrimitives.ReadUInt16LittleEndian(boot[19..]) is var t16 and > 0 ? t16 : BinaryPrimitives.ReadUInt32LittleEndian(boot[32..]);
        long fatSize = BinaryPrimitives.ReadUInt16LittleEndian(boot[22..]) is var f16 and > 0 ? f16 : BinaryPrimitives.ReadUInt32LittleEndian(boot[36..]);
        int reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot[14..]);
        int fats = boot[16];
        if (reserved == 0 || fats == 0 || fatSize == 0) return FsType.Unknown;
        long data = total - reserved - fats * fatSize - (rootEntries * 32 + bps - 1) / bps;
        long clusters = data / spc;
        return clusters < 4085 ? FsType.Fat12 : clusters < 65525 ? FsType.Fat16 : FsType.Fat32;
    }

    public static FsType Detect(BlockDevice volume) => Detect(volume.Read(0, 512));

    public static string Text(FsType fs) => fs switch
    {
        FsType.Ntfs => "NTFS",
        FsType.ExFat => "exFAT",
        FsType.Fat12 => "FAT12",
        FsType.Fat16 => "FAT16",
        FsType.Fat32 => "FAT32",
        _ => Util.L.T("unbekannt", "unknown"),
    };
}
