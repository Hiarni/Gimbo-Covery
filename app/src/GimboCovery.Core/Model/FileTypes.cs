namespace GimboCovery.Core.Model;

public enum FileKind
{
    Photo,
    Video,
    Music,
    Document,
    Archive,
    Other,
}

public static class FileTypes
{
    private static readonly Dictionary<string, FileKind> Map = Build();

    private static Dictionary<string, FileKind> Build()
    {
        var d = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        void Add(FileKind k, string list)
        {
            foreach (var e in list.Split(' ')) d[e] = k;
        }
        Add(FileKind.Photo, "jpg jpeg png gif bmp tif tiff webp heic heif avif cr2 cr3 nef arw dng orf rw2 raf psd svg ico");
        Add(FileKind.Video, "mp4 m4v mov avi mkv webm wmv mpg mpeg 3gp mts m2ts ts ogv flv");
        Add(FileKind.Music, "mp3 flac wav m4a aac ogg opus wma aiff aif mid amr");
        Add(FileKind.Document, "pdf doc docx xls xlsx ppt pptx odt ods odp rtf txt csv md html htm xml json epub msg db");
        Add(FileKind.Archive, "zip rar 7z gz tar bz2 xz iso cab");
        return d;
    }

    public static FileKind KindOf(string extension) => Map.TryGetValue(extension.TrimStart('.'), out var k) ? k : FileKind.Other;
}
