using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboCovery.Core.Audio;
using GimboCovery.Core.Online;

namespace GimboCovery.App;

/// <summary>Erfundene Bibliothek für die README-Bilder. Keine echten Dateien, keine Netzabfragen.</summary>
public sealed class DemoData
{
    public const string Root = @"D:\Musik\Neu";

    public List<TrackInfo> Tracks { get; } = [];

    public List<ReleaseHit> Hits { get; } =
    [
        new("it:1", "Album Eins", "Band A", "2021-03-12", "", 5, "", 100) { Cover = "a" },
        new("dz:2", "Album Eins", "Band A", "2021-03-12", "", 5, "", 100) { Cover = "a" },
        new("it:3", "Album Eins (Deluxe Edition)", "Band A", "2022-10-01", "", 8, "", 86) { Cover = "b" },
        new("dz:4", "Album Eins – Live", "Band A", "2023-05-19", "", 11, "", 72) { Cover = "b" },
    ];

    /// <summary>Das Album zum ersten Treffer; der fünfte Titel ist länger als die Datei (zeigt die Prüfung der Zuordnung).</summary>
    public Release Release { get; } = new("it:1", "Album Eins", "Band A", "2021-03-12", "Indie",
        new[] { "Morgenlicht", "Über den Dächern", "Nachtzug", "Kein Weg zurück", "Leiser werden" }
            .Select((t, i) => new ReleaseTrack(1, i + 1, t, "Band A", TimeSpan.FromSeconds(200 + i * 17 + (i == 4 ? 9 : 0)), $"it:{10 + i}")).ToList(), 1);

    private readonly Dictionary<string, byte[]> _covers = [];

    public DemoData()
    {
        string[] eins = ["Morgenlicht", "Über den Dächern", "Nachtzug", "Kein Weg zurück", "Leiser werden"];
        for (var i = 0; i < eins.Length; i++)
            Tracks.Add(new TrackInfo($@"{Root}\Band A\Album Eins\{i + 1:00} - {eins[i]}.flac")
            {
                Title = eins[i], Artist = "Band A", AlbumArtist = "Band A", Album = "Album Eins", Year = 2021,
                Track = (uint)(i + 1), TrackCount = 5, Genre = "Indie", Codec = Codec.Flac, Bitrate = 940 + i * 23,
                SampleRate = 44100, BitsPerSample = 16, Covers = 1, Duration = TimeSpan.FromSeconds(200 + i * 17),
            });
        string[] wild = ["track01", "track02", "track03"];
        foreach (var w in wild)
            Tracks.Add(new TrackInfo($@"{Root}\Rip 2019\{w}.wav") { Codec = Codec.Wav, Bitrate = 1411, SampleRate = 44100, BitsPerSample = 16 });
        string[] b = ["Sommer in der Stadt", "Papierflieger", "Wenn der Regen kommt"];
        for (var i = 0; i < b.Length; i++)
            Tracks.Add(new TrackInfo($@"{Root}\Sängerin B - Fenster\{b[i]}.mp3")
            {
                Title = b[i], Artist = "Sängerin B", AlbumArtist = "Sängerin B", Album = "Fenster", Year = 2019,
                Track = (uint)(i + 1), Genre = "Pop", Codec = Codec.Mp3, Bitrate = 320, SampleRate = 44100, Covers = 1,
            });
        string[] c = ["Zwei Stimmen", "Am Fluss"];
        for (var i = 0; i < c.Length; i++)
            Tracks.Add(new TrackInfo($@"{Root}\Duo C\Live\{i + 1:00} {c[i]}.m4a")
            {
                Title = c[i], Artist = "Duo C", AlbumArtist = "Duo C", Album = "Live im Saal", Year = 2023,
                Track = (uint)(i + 1), Disc = 1, DiscCount = 2, Genre = "Folk", Codec = Codec.Aac, Bitrate = 256, SampleRate = 48000,
            });
        // Sampler: Albuminterpret „Various Artists“, darum bleibt der Interpret im Dateinamen ({Titelinterpret})
        (string Artist, string Title)[] d = [("Gruppe D", "Sommerwind"), ("Künstlerin E", "Nachtlicht")];
        for (var i = 0; i < d.Length; i++)
            Tracks.Add(new TrackInfo($@"{Root}\Sommer Mix\{d[i].Artist} - {d[i].Title}.mp3")
            {
                Title = d[i].Title, Artist = d[i].Artist, AlbumArtist = "Various Artists", Album = "Sommer Mix 2024", Year = 2024,
                Track = (uint)(i + 1), Genre = "House", Codec = Codec.Mp3, Bitrate = 256, SampleRate = 44100,
                Duration = TimeSpan.FromSeconds(214 + i * 30),
            });
        // dasselbe Lied noch einmal verlustfrei: für den Filter „Doppelte“
        Tracks.Add(new TrackInfo($@"{Root}\Downloads\Gruppe D - Sommerwind.flac")
        {
            Title = "Sommerwind", Artist = "Gruppe D", Genre = "House", Codec = Codec.Flac, Bitrate = 1010, SampleRate = 44100,
            BitsPerSample = 16, Duration = TimeSpan.FromSeconds(215),
        });
        // Länge und Größe, damit die Schätzung beim Konvertieren etwas zeigt
        for (var i = 0; i < Tracks.Count; i++)
        {
            var t = Tracks[i];
            var sec = t.Duration > TimeSpan.Zero ? t.Duration.TotalSeconds : 190 + i * 13;
            Tracks[i] = t with { Duration = TimeSpan.FromSeconds(sec), Size = (long)(t.Bitrate * 1000 / 8.0 * sec) };
        }
    }

    private readonly Dictionary<string, ImageSource> _thumbs = [];

    /// <summary>Kleines Cover für die Liste im Bildschirmfoto-Modus.</summary>
    public ImageSource? Thumb(TrackInfo info)
    {
        if (_thumbs.TryGetValue(info.Album, out var t)) return t;
        if (CoverFor(info) is not { } png) return null;
        var b = new BitmapImage();
        b.BeginInit();
        b.StreamSource = new MemoryStream(png);
        b.DecodePixelWidth = 64;
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.EndInit();
        b.Freeze();
        return _thumbs[info.Album] = b;
    }

    /// <summary>Gemaltes Cover je Album (Verlauf mit Kreisen), damit die Bilder nicht leer wirken.</summary>
    public byte[]? CoverFor(TrackInfo info)
    {
        if (info.Covers == 0) return null;
        if (_covers.TryGetValue(info.Album, out var png)) return png;
        var (a, b) = info.Album == "Album Eins" ? (Color.FromRgb(0x1F, 0x8F, 0x9A), Color.FromRgb(0x2B, 0x2F, 0x6B)) : (Color.FromRgb(0xE0, 0x8A, 0x3C), Color.FromRgb(0x8E, 0x2C, 0x55));
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(a, b, 45), null, new Rect(0, 0, 300, 300));
            var ring = new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), 6);
            dc.DrawEllipse(null, ring, new Point(150, 150), 90, 90);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)), null, new Point(150, 150), 22, 22);
        }
        var rtb = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return _covers[info.Album] = ms.ToArray();
    }
}
