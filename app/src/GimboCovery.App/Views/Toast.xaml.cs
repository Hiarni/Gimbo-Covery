using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GimboCovery.App.Controls;
using GimboCovery.App.ViewModels;

namespace GimboCovery.App.Views;

/// <summary>Benachrichtigung unten rechts. Nimmt keinen Fokus, geht nach 9 s (nicht unter der Maus), höchstens drei übereinander.</summary>
public partial class Toast : Window
{
    private static readonly List<Toast> Shown = [];

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(9) };
    private readonly Note _note;
    private readonly Action _open;
    private bool _closing;

    /// <param name="open">Holt das Fenster nach vorn.</param>
    public Toast(Note note, Action open)
    {
        InitializeComponent();
        Language = App.Lang;
        (_note, _open) = (note, open);
        TitleText.Text = note.Title;
        BodyText.Text = note.Text;
        Ico.Symbol = note.Icon;
        var (tint, head) = note.Tone switch
        {
            Tone.Ok => ("OkBrush", "OkTint"),
            Tone.Warn => ("WarnBrush", "WarnTint"),
            Tone.Error => ("ErrBrush", "ErrTint"),
            _ => ("Text1", "InfoTint"),
        };
        Tint.SetKey(Ico, tint);
        Tint.SetKey(Head, head);
        if (note.ActionText is null) Head.CornerRadius = new CornerRadius(11);
        if (note.ActionText is { } text)
        {
            ActionBtn.Content = text;
            ActionBtn.Visibility = Visibility.Visible;
        }

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, GwlExStyle, GetWindowLong(h, GwlExStyle) | WsExNoActivate | WsExToolWindow);
        };
        Loaded += (_, _) =>
        {
            Restack();
            if (App.Demo is null) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        };
        _timer.Tick += (_, _) => FadeOut();
        MouseEnter += (_, _) => _timer.Stop();
        MouseLeave += (_, _) => _timer.Start();
        MouseLeftButtonUp += (_, _) =>
        {
            _open();
            FadeOut();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            Shown.Remove(this);
            Restack();
        };
    }

    public static void Show(Note note, Action open)
    {
        // eine schon ausblendende zählt nicht mehr
        if (Shown.Where(t => !t._closing).ToList() is { Count: >= 3 } full) full[0].FadeOut();
        var toast = new Toast(note, open);
        Shown.Add(toast);
        toast.Show();
        toast._timer.Start();
    }

    public static void CloseAll()
    {
        foreach (var t in Shown.ToList()) t.Close();
    }

    private static void Restack()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom - 2;
        foreach (var t in Enumerable.Reverse(Shown).Where(t => t.IsLoaded))
        {
            t.Left = area.Right - t.ActualWidth - 2;
            t.Top = bottom - t.ActualHeight;
            // die Schattenränder (je 16) dürfen sich überlappen
            bottom = t.Top + 22;
        }
    }

    private void FadeOut()
    {
        if (_closing) return;
        _closing = true;
        _timer.Stop();
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    private void OnClose(object sender, RoutedEventArgs e) => FadeOut();

    private void OnAction(object sender, RoutedEventArgs e)
    {
        if (_note.OpensWindow) _open();
        _note.Action?.Invoke();
        FadeOut();
    }

    private const int GwlExStyle = -20, WsExNoActivate = 0x08000000, WsExToolWindow = 0x00000080;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
}
