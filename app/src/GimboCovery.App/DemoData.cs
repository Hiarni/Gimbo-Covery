using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GimboCovery.App.ViewModels;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;

namespace GimboCovery.App;

/// <summary>Erfundene Laufwerke und Funde für die Bildschirmfotos; liest kein echtes Laufwerk.</summary>
public sealed class DemoData
{
    private static BlockDevice None() => throw new InvalidOperationException();

    public void Fill(MainViewModel vm)
    {
        void Src(SourceKind k, string title, string detail, FsType fs, double gb, string? root = null, bool trim = false) =>
            vm.Sources.Add(new SourceRow { Kind = k, IsWhole = k == SourceKind.Disk, Title = title, Detail = detail, Fs = fs, Size = (long)(gb * 1e9), Root = root, TrimWarning = trim, Open = None });
        Src(SourceKind.Disk, "SanDisk Ultra USB 3.0", "USB · " + L.T("Wechseldatenträger", "removable"), FsType.Unknown, 64.0);
        Src(SourceKind.Volume, "USB-Stick (E:)", "", FsType.ExFat, 64.0, @"E:\");
        Src(SourceKind.Disk, "Samsung SSD 990 PRO 2TB", "NVMe · SSD", FsType.Unknown, 2000.4, trim: true);
        Src(SourceKind.Volume, L.T("Lokaler Datenträger (C:)", "Local disk (C:)"), L.T("Windows-Laufwerk", "Windows drive"), FsType.Ntfs, 1999.8, @"C:\", true);
        Src(SourceKind.Disk, "WDC WD20EZRZ-00Z5HB0", "SATA · HDD", FsType.Unknown, 2000.4);
        Src(SourceKind.Volume, L.T("Fotos (D:)", "Photos (D:)"), "", FsType.Ntfs, 2000.4, @"D:\");
        Src(SourceKind.Volume, L.T("Partition ohne Buchstaben", "Partition without letter"), "", FsType.Unknown, 120.0);

        vm.Phones.Add(new Core.Android.PhoneDevice("37121FDJH00142", "device", "Pixel 8"));
        vm.Phone = vm.Phones[0];
        vm.AdbPath = @"C:\Program Files\Gimbo Covery\platform-tools\adb.exe";
        vm.ImageResult = L.T("Fertig: 64 GB ohne Lesefehler.", "Done: 64 GB without read errors.");

        vm.ResultsTitle = L.T("Schnellsuche · USB-Stick (E:)", "Quick scan · USB stick (E:)");
        var when = new DateTime(2026, 11, 28, 14, 12, 0);
        int n = 0;
        void Add(string name, string folder, long size, Origin o, Chance c, string note = "", (Color, Color)? photo = null)
        {
            var t = when.AddMinutes(-37 * n++);
            byte[]? img = photo is { } p ? Picture(p.Item1, p.Item2) : null;
            vm.Demo(new FoundFile
            {
                Name = name, Folder = folder, Size = size, Modified = t, Origin = o, Chance = c, Note = note,
                Open = () => img is null ? Stream.Null : new MemoryStream(img),
            });
        }
        var dcim = @"DCIM\Camera";
        Add("IMG_20261127_183402.jpg", dcim, 3_912_448, Origin.Deleted, Chance.Good, photo: (Color.FromRgb(0xF2, 0x99, 0x4A), Color.FromRgb(0x6A, 0x3D, 0x9A)));
        Add("IMG_20261127_183417.jpg", dcim, 4_108_221, Origin.Deleted, Chance.Good, photo: (Color.FromRgb(0x56, 0xCC, 0xF2), Color.FromRgb(0x2F, 0x80, 0xED)));
        Add("IMG_20261127_190251.jpg", dcim, 3_655_870, Origin.Deleted, Chance.Good, photo: (Color.FromRgb(0x11, 0x99, 0x8E), Color.FromRgb(0x38, 0xEF, 0x7D)));
        Add("IMG_20261128_101544.jpg", dcim, 4_402_115, Origin.Deleted, Chance.Partial, photo: (Color.FromRgb(0xEE, 0x9C, 0xA7), Color.FromRgb(0xFF, 0xDD, 0xE1)));
        Add("VID_20261128_102003.mp4", dcim, 184_221_904, Origin.Deleted, Chance.Good);
        Add("Bewerbung Lebenslauf.docx", L.T(@"Dokumente\Bewerbung", @"Documents\Application"), 48_210, Origin.Deleted, Chance.Good);
        Add("Steuer 2025.pdf", L.T(@"Dokumente\Finanzen", @"Documents\Finances"), 1_204_993, Origin.Deleted, Chance.Good);
        Add("Haushaltsbuch.xlsx", L.T(@"Dokumente\Finanzen", @"Documents\Finances"), 92_388, Origin.Deleted, Chance.Poor);
        Add("Urlaub Kroatien.zip", "", 512_002_118, Origin.Deleted, Chance.Partial);
        Add("Sprachnotiz 14.m4a", L.T("Aufnahmen", "Recordings"), 2_884_002, Origin.Deleted, Chance.Good);
        Add("Präsentation final (2).pptx", L.T(@"Dokumente\Arbeit", @"Documents\Work"), 8_334_120, Origin.RecycleBin, Chance.Good, L.T("Gelöscht am 26.11.2026", "Deleted on 26 Nov 2026"));
        Add("Notizen.txt", L.T(@"Dokumente\Arbeit", @"Documents\Work"), 3_201, Origin.ShadowCopy, Chance.Good, L.T("Ältere Fassung, Stand 20.11.2026", "Older version, as of 20 Nov 2026"));
        for (int i = 1; i <= 6; i++)
            Add($"{L.T("Foto", "Photo")}_{i:000000}.jpg", "", 2_000_000 + i * 311_007, Origin.DeepScan, i == 4 ? Chance.Partial : Chance.Good, photo: (Color.FromRgb((byte)(40 * i), 0x80, 0xC0), Color.FromRgb(0x20, (byte)(30 * i), 0x60)));
        vm.Demo(null);
        vm.Found[0].Marked = vm.Found[1].Marked = vm.Found[2].Marked = true;
    }

    private static byte[] Picture(Color a, Color b)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(a, b, 90), null, new Rect(0, 0, 640, 420));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, 420), true, true);
                c.PolyLineTo([new(0, 300), new(180, 170), new(300, 260), new(450, 120), new(640, 280), new(640, 420)], true, true);
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(150, 20, 20, 40)), null, g);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(220, 255, 240, 200)), null, new Point(520, 90), 38, 38);
        }
        var rtb = new RenderTargetBitmap(640, 420, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
