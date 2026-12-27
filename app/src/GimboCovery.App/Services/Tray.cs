using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using GimboCovery.App.Controls;
using GimboCovery.App.ViewModels;
using GimboCovery.App.Views;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;
using Forms = System.Windows.Forms;
using MenuItem = System.Windows.Controls.MenuItem;
using TextBlock = System.Windows.Controls.TextBlock;

namespace GimboCovery.App.Services;

/// <summary>Symbol im Infobereich: Klick zeigt die Karte, Doppelklick das Fenster, Rechtsklick das Menü.</summary>
public sealed class Tray : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly MainViewModel _vm;
    private readonly Action<string?> _open;
    private readonly Action _exit;
    private TrayFlyout? _card;
    private ContextMenu? _menu;
    private DateTime _lastDouble;

    /// <param name="open">Fenster zeigen, mit Seite oder ohne.</param>
    public Tray(MainViewModel vm, Action<string?> open, Action exit)
    {
        (_vm, _open, _exit) = (vm, open, exit);
        // startet der Explorer neu, muss das Symbol neu hinein; ohne Freigabe erreicht seine Nachricht ein Programm mit Adminrechten nicht
        ChangeWindowMessageFilter(RegisterWindowMessageW("TaskbarCreated"), 1);
        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/GimboCovery-tray.ico")).Stream;
        _icon = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize) };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ToggleCard();
            else if (e.Button == Forms.MouseButtons.Right) ShowMenu();
        };
        _icon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Left) return;
            _lastDouble = DateTime.UtcNow;
            HideCard();
            _open(null);
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.CurrentJob) or nameof(MainViewModel.TaskbarValue)) UpdateText();
        };
        UpdateText();
    }

    public bool Visible
    {
        get => _icon.Visible;
        set
        {
            _icon.Visible = value;
            if (!value) HideCard();
        }
    }

    private void UpdateText()
    {
        var t = "Gimbo Covery" + (_vm.CurrentJob is { } j ? $" · {j.Percent} · {j.Title}" : "");
        // Windows erlaubt 127 Zeichen; nur bei Änderung setzen, die Suche meldet viermal je Sekunde
        t = t.Length > 127 ? t[..127] : t;
        if (_icon.Text != t) _icon.Text = t;
    }

    private void ShowCard(System.Drawing.Point at)
    {
        if (_card is null)
        {
            _card = new TrayFlyout(_vm, _open);
            _card.Closed += (_, _) => _card = null; // Alt+F4 schließt sie wirklich
        }
        _card.ShowAt(at);
        TakeForeground(new WindowInteropHelper(_card).Handle);
    }

    private void ToggleCard()
    {
        var cursor = Forms.Cursor.Position;
        // der erste Klick eines Doppelklicks soll die Karte nicht kurz aufblitzen lassen
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime * 0.6) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if ((DateTime.UtcNow - _lastDouble).TotalMilliseconds < Forms.SystemInformation.DoubleClickTime * 2) return;
            if (_card is { IsVisible: true }) HideCard();
            // hat genau dieser Klick die Karte gerade geschlossen (Fokus verloren), nicht wieder öffnen
            else if (_card is null || (DateTime.UtcNow - _card.HiddenAt).TotalMilliseconds >= 400) ShowCard(cursor);
        };
        timer.Start();
    }

    private void HideCard()
    {
        if (_card is { IsVisible: true }) _card.Hide();
    }

    private void ShowMenu()
    {
        HideCard();
        if (_menu is { IsOpen: true }) _menu.IsOpen = false;
        var menu = BuildMenu();
        menu.Placement = PlacementMode.MousePoint;
        menu.Closed += (_, _) =>
        {
            if (_menu == menu) _menu = null;
        };
        _menu = menu;
        menu.IsOpen = true;
        // ohne Vordergrund schließt das Menü nicht beim Klick daneben, Pfeiltasten und Esc gehen nicht
        if (PresentationSource.FromVisual(menu) is HwndSource source) TakeForeground(source.Handle);
    }

    public ContextMenu BuildMenu()
    {
        var menu = new ContextMenu { MinWidth = 270, Language = App.Lang };
        void Add(string text, SymbolRegular icon, Action click, string? tint = null, bool bold = false)
        {
            var symbol = new SymbolIcon { Symbol = icon, FontSize = 16 };
            if (tint is not null) Tint.SetKey(symbol, tint);
            var item = new MenuItem { Header = text, Icon = symbol, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }

        menu.Items.Add(StatusItem());
        menu.Items.Add(new Separator());
        Add(L.T("Gimbo Covery öffnen", "Open Gimbo Covery"), SymbolRegular.WindowNew24, () => _open(null), bold: true);
        Add(L.T("Stand anzeigen", "Show status"), SymbolRegular.Gauge24, () => ShowCard(Forms.Cursor.Position));
        menu.Items.Add(new Separator());
        Add(L.T("Laufwerk durchsuchen …", "Search a drive …"), SymbolRegular.HardDrive20, () => _open("drives"));
        Add(L.T("Handy durchsuchen …", "Search a phone …"), SymbolRegular.Phone24, () => _open("phone"));
        Add(L.T("Abbild anlegen …", "Create an image …"), SymbolRegular.Copy24, () => _open("image"));
        if (_vm.CurrentJob is { CanCancel: true, Cancelling: false } job)
            Add(L.T("Abbrechen", "Cancel"), SymbolRegular.Dismiss24, () => job.CancelCommand.Execute(null), "ErrBrush");
        menu.Items.Add(new Separator());
        Add(L.T("Funde", "Found files"), SymbolRegular.DocumentSearch24, () => _open("found"));
        Add(L.T("Einstellungen", "Settings"), SymbolRegular.Settings24, () => _open("settings"));
        menu.Items.Add(new Separator());
        Add(L.T("Beenden", "Exit"), SymbolRegular.Power24, _exit);
        return menu;
    }

    /// <summary>Oberste Zeile: Stand in Worten, nicht anklickbar.</summary>
    private MenuItem StatusItem()
    {
        var job = _vm.CurrentJob;
        var parts = job is not null ? [job.Percent, job.Count]
            : new List<string> { L.T($"{_vm.FoundText} Funde", $"{_vm.FoundText} found"), _vm.DriveCount == 1 ? L.T("1 Laufwerk", "1 drive") : L.T($"{_vm.DriveCount} Laufwerke", $"{_vm.DriveCount} drives") };
        if (job is null && _vm.PhoneReady) parts.Add(_vm.PhoneName);

        var title = new TextBlock { Text = job?.Title ?? L.T("Bereit", "Ready"), MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = job is null ? FontWeights.Normal : FontWeights.SemiBold };
        var line = new TextBlock { Text = string.Join(" · ", parts.Where(p => p.Length > 0)), FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0) };
        Tint.SetKey(line, "Text3");
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
        panel.Children.Add(title);
        panel.Children.Add(line);
        var icon = new SymbolIcon { Symbol = job?.Icon ?? SymbolRegular.CheckmarkCircle24, FontSize = 16 };
        Tint.SetKey(icon, job is null ? "OkBrush" : "WarnBrush");
        return new MenuItem { Header = panel, Icon = icon, Focusable = false, IsHitTestVisible = false };
    }

    private static void TakeForeground(IntPtr hwnd) => SetForegroundWindow(hwnd);

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilter(uint message, uint action);

    public void Dispose()
    {
        if (_menu is not null) _menu.IsOpen = false;
        _card?.Close();
        _icon.Visible = false;
        _icon.Dispose();
    }
}
