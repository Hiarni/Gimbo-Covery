using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Android;
using GimboCovery.Core.Model;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

public sealed partial class MainViewModel
{
    public ObservableCollection<PhoneDevice> Phones { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PhoneReady))]
    private PhoneDevice? _phone;

    /// <summary>adb.exe, wenn vorhanden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAdb), nameof(NoAdb), nameof(AdbText))]
    private string? _adbPath;

    public bool HasAdb => AdbPath is not null;
    public string AdbText => AdbPath ?? L.T("Noch nicht da. Wird nur fürs Handy gebraucht und kommt direkt von Google (etwa 7 MB).", "Not there yet. Only needed for the phone, downloaded straight from Google (about 7 MB).");
    public bool NoAdb => AdbPath is null;
    public bool PhoneReady => Phone is { State: "device" };

    [ObservableProperty] private string _phoneStatus = "";
    [ObservableProperty] private string _pairAddress = "";
    [ObservableProperty] private string _pairCode = "";
    [ObservableProperty] private string _connectAddress = "";

    public void FindAdb() => AdbPath = Adb.Find(Settings.AdbPath);

    [RelayCommand]
    private async Task DownloadAdb()
    {
        if (Waiting()) return;
        var cts = new CancellationTokenSource();
        var job = StartJob(L.T("Lädt die Android-Werkzeuge (adb) von Google", "Downloading the Android tools (adb) from Google"), SymbolRegular.ArrowDownload24, cts.Cancel);
        try
        {
            using var http = AppUpdate.CreateClient();
            AdbPath = await Adb.DownloadAsync(http, new Progress<double>(p => job.Update(p, $"{p * 100:0} %", "dl.google.com")), cts.Token);
            await RefreshPhones();
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            Show(L.T("Download gescheitert: ", "Download failed: ") + ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            job.End();
            cts.Dispose();
        }
    }

    [RelayCommand]
    public async Task RefreshPhones()
    {
        FindAdb();
        if (AdbPath is not { } adb || App.Demo is not null) return;
        var serial = Phone?.Serial;
        var list = await Task.Run(() => Adb.Devices(adb));
        Phones.Clear();
        foreach (var p in list) Phones.Add(p);
        Phone = Phones.FirstOrDefault(p => p.Serial == serial) ?? Phones.FirstOrDefault();
        PhoneStatus = Phones.Count == 0
            ? L.T("Kein Handy gefunden. USB-Debugging einschalten und das Kabel anstecken (oder unten kabellos verbinden).", "No phone found. Turn on USB debugging and plug in the cable (or connect wirelessly below).")
            : Phones.Any(p => p.State == "unauthorized")
                ? L.T("Am Handy „USB-Debugging zulassen“ bestätigen, dann Aktualisieren.", "Confirm “Allow USB debugging” on the phone, then refresh.")
                : "";
    }

    [RelayCommand]
    private async Task Pair()
    {
        if (AdbPath is not { } adb || PairAddress.Trim().Length == 0 || PairCode.Trim().Length == 0) return;
        var (ok, msg) = await Task.Run(() => Adb.Pair(adb, PairAddress.Trim(), PairCode.Trim()));
        Show(msg, ok ? InfoBarSeverity.Success : InfoBarSeverity.Error);
    }

    [RelayCommand]
    private async Task Connect()
    {
        if (AdbPath is not { } adb || ConnectAddress.Trim().Length == 0) return;
        var (ok, msg) = await Task.Run(() => Adb.Connect(adb, ConnectAddress.Trim()));
        Show(msg, ok ? InfoBarSeverity.Success : InfoBarSeverity.Error);
        if (ok) await RefreshPhones();
    }

    [RelayCommand]
    private async Task ScanPhone()
    {
        if (AdbPath is not { } adb || Phone is not { State: "device" } phone || Waiting()) return;
        ClearResults();
        ResultsTitle = L.T("Handy", "Phone") + " · " + (phone.Model.Length > 0 ? phone.Model : phone.Serial);
        ResultsDisk = -1;
        Navigate?.Invoke(typeof(Pages.ResultsPage));
        var cts = new CancellationTokenSource();
        var job = StartJob(ResultsTitle, SymbolRegular.Phone24, cts.Cancel);
        string stage = "";
        double fraction = 0;
        var ctx = new ScanContext(Enqueue, cts.Token, (f, s) => (fraction, stage) = (f, s));
        var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        tick.Tick += (_, _) =>
        {
            Flush();
            job.Update(fraction, L.T($"{ctx.Count:N0} Funde", $"{ctx.Count:N0} found"), stage);
        };
        tick.Start();
        try
        {
            await Task.Run(() => Adb.Scan(adb, phone.Serial, ctx));
            Flush();
            Show(L.T($"{ctx.Count:N0} Dateien gefunden.", $"{ctx.Count:N0} files found."), ctx.Count == 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success);
        }
        catch (OperationCanceledException)
        {
            Flush();
            Show(L.T("Abgebrochen.", "Cancelled."), InfoBarSeverity.Warning);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException)
        {
            Flush();
            Show(ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            tick.Stop();
            job.End();
            cts.Dispose();
        }
    }
}
