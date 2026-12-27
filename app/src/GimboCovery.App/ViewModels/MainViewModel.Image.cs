using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Disk;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

public sealed partial class MainViewModel
{
    [ObservableProperty] private string _imageResult = "";

    /// <summary>Kopiert die Quelle Sektor für Sektor in eine Datei, aus der sich dann retten lässt.</summary>
    [RelayCommand]
    private async Task CreateImage()
    {
        if (Source is not { Kind: not SourceKind.Image } src || Waiting()) return;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = L.T("Abbild speichern (auf einem anderen Laufwerk)", "Save image (on another drive)"),
            FileName = $"{CleanName(src.Title)} {DateTime.Now:yyyy-MM-dd}.img",
            Filter = L.T("Abbild", "Image") + " (*.img)|*.img",
            InitialDirectory = Directory.Exists(Settings.LastImageFolder) ? Settings.LastImageFolder : "",
        };
        if (App.Demo is not null || dlg.ShowDialog() != true) return;
        var file = dlg.FileName;
        if (src.DiskNumber >= 0 && Drives.DiskOf(file) == src.DiskNumber)
        {
            Show(L.T("Das Abbild muss auf einem anderen Datenträger liegen.", "The image must be on another disk."), Tone.Error);
            return;
        }
        var drive = new DriveInfo(Path.GetPathRoot(file)!);
        if (drive.IsReady && drive.AvailableFreeSpace < src.Size)
        {
            Show(L.T($"Zu wenig Platz: das Abbild braucht {Fmt.Bytes(src.Size)}, frei sind {Fmt.Bytes(drive.AvailableFreeSpace)}.",
                     $"Not enough space: the image needs {Fmt.Bytes(src.Size)}, {Fmt.Bytes(drive.AvailableFreeSpace)} are free."), Tone.Error);
            return;
        }
        Settings.LastImageFolder = Path.GetDirectoryName(file) ?? "";
        SaveSettings();
        var cts = new CancellationTokenSource();
        var job = StartJob(L.T($"Legt ein Abbild von {src.Title} an", $"Creating an image of {src.Title}"), L.T("Abbild", "Image"), SymbolRegular.Copy24, cts.Cancel);
        try
        {
            var r = await Task.Run(() =>
            {
                using var dev = src.Open();
                return Imager.Copy(dev, file, new Progress<(long Done, long Total, long Bad)>(p =>
                {
                    job.Update((double)p.Done / Math.Max(1, p.Total), $"{Fmt.Bytes(p.Done)} / {Fmt.Bytes(p.Total)}");
                    if (p.Bad > 0) job.SetExtra(L.T("Unlesbar", "Unreadable"), Fmt.Bytes(p.Bad));
                }), cts.Token);
            });
            ImageResult = r.BadBytes == 0
                ? L.T($"Fertig: {Fmt.Bytes(r.Bytes)} ohne Lesefehler.", $"Done: {Fmt.Bytes(r.Bytes)} without read errors.")
                : L.T($"Fertig: {Fmt.Bytes(r.Bytes)}, davon {Fmt.Bytes(r.BadBytes)} unlesbar (mit Nullen gefüllt).", $"Done: {Fmt.Bytes(r.Bytes)}, {Fmt.Bytes(r.BadBytes)} of it unreadable (filled with zeros).");
            Show(ImageResult + L.T(" Das Abbild steht jetzt oben in der Laufwerksliste.", " The image is now at the top of the drive list."), Tone.Ok);
            AddImage(file);
            Finish(job, L.T("Abbild fertig", "Image finished"), Path.GetFileName(file) + ": " + ImageResult, r.BadBytes == 0 ? Tone.Ok : Tone.Warn, L.T("Daraus retten", "Recover from it"), () => Page = "drives");
        }
        catch (OperationCanceledException)
        {
            Show(L.T($"Abbild abgebrochen. Was schon gelesen war, liegt als „{Path.GetFileName(file)}.part“ daneben.", $"Image cancelled. What was already read is in \"{Path.GetFileName(file)}.part\" next to it."), Tone.Warn);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, Tone.Error);
            Finish(job, L.T("Abbild gescheitert", "Image failed"), ex.Message, Tone.Error);
        }
        finally
        {
            job.End();
            cts.Dispose();
        }
    }

    private static string CleanName(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}
