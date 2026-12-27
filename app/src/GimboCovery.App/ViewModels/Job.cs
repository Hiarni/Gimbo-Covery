using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

/// <summary>Laufender Vorgang für Titelleiste, Fortschrittskarte, Ring und Infobereich; die Zeiten laufen jede Sekunde mit.</summary>
public sealed partial class Job : ObservableObject
{
    private readonly ObservableCollection<Job> _owner;
    private readonly Action? _cancel;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Eta _eta;
    private bool _ended;

    [ObservableProperty] private double _value;
    [ObservableProperty] private string _count = "";
    [ObservableProperty] private string _now = "";
    [ObservableProperty] private string _extraLabel = "";
    [ObservableProperty] private string _extra = "";
    [ObservableProperty] private string _elapsed = "0:00";
    [ObservableProperty] private string _remaining = "";
    [ObservableProperty] private string _endsAt = "–";
    [ObservableProperty] private bool _cancelling;
    /// <summary>Erst nach ein paar Sekunden lohnen Restzeit und Kennzahlen; kurze Vorgänge zeigen nur den Balken.</summary>
    [ObservableProperty] private bool _isLong;

    public string Title { get; }
    /// <summary>Ein Wort für den Ring der Übersicht und Überschriften von Hinweisen.</summary>
    public string Short { get; }
    public SymbolRegular Icon { get; }
    public TimeSpan Duration => DateTime.Now - _eta.Start;
    public bool CanCancel => _cancel is not null;
    public string Percent => $"{Math.Clamp(Value, 0, 1) * 100:0} %";
    public bool HasExtra => Extra.Length > 0;
    public bool HasNow => Now.Length > 0;

    private Job(ObservableCollection<Job> owner, string title, string brief, SymbolRegular icon, Action? cancel, DateTime? start = null)
    {
        (_owner, Title, Short, Icon, _cancel, _eta) = (owner, title, brief, icon, cancel, new Eta(start));
        _timer.Tick += (_, _) => Tick();
        Tick();
    }

    /// <summary><see cref="End"/> nimmt ihn wieder heraus.</summary>
    public static Job Start(ObservableCollection<Job> owner, string title, string brief, SymbolRegular icon, Action? cancel = null)
    {
        var job = new Job(owner, title, brief, icon, cancel);
        owner.Add(job);
        job._timer.Start();
        return job;
    }

    /// <summary><paramref name="value"/> 0…1, <paramref name="count"/> etwa „3 von 12“.</summary>
    public void Update(double value, string count, string now = "")
    {
        Count = count;
        Now = now;
        Value = Math.Clamp(value, 0, 1);
        Tick();
    }

    public void SetExtra(string label, string value)
    {
        ExtraLabel = label;
        Extra = value;
    }

    public void End()
    {
        _timer.Stop();
        _ended = true;
        _owner.Remove(this);
    }

    [RelayCommand]
    private void Cancel()
    {
        // im offenen Tray-Menü steht „Abbrechen“ noch, wenn der Vorgang schon zu Ende ist
        if (_ended || Cancelling || _cancel is null) return;
        Cancelling = true;
        _cancel();
    }

    partial void OnValueChanged(double value) => OnPropertyChanged(nameof(Percent));
    partial void OnNowChanged(string value) => OnPropertyChanged(nameof(HasNow));
    partial void OnExtraChanged(string value) => OnPropertyChanged(nameof(HasExtra));

    private void Tick()
    {
        var n = DateTime.Now;
        Elapsed = Eta.Clock(n - _eta.Start);
        if (n - _eta.Start >= TimeSpan.FromSeconds(4)) IsLong = true;
        if (_eta.Remaining(Value, n) is { } r)
        {
            Remaining = About(r);
            EndsAt = $"{n + r:HH:mm}";
        }
        else
        {
            Remaining = Value >= 1 ? "0:00" : L.T("wird berechnet …", "estimating …");
            EndsAt = "–";
        }
    }

    // „etwa 12 min“ statt „11:55“, das sähe neben „Fertig gegen“ wie eine Uhrzeit aus
    private static string About(TimeSpan r) => r.TotalMinutes < 1 ? L.T("unter 1 min", "under 1 min")
        : r.TotalMinutes < 60 ? L.T($"etwa {Math.Ceiling(r.TotalMinutes):0} min", $"about {Math.Ceiling(r.TotalMinutes):0} min")
        : L.T($"etwa {(int)r.TotalHours} h {r.Minutes} min", $"about {(int)r.TotalHours} h {r.Minutes} min");

    /// <summary>Nur für Bildschirmfotos.</summary>
    public static Job Demo(ObservableCollection<Job> owner, string title, string brief, SymbolRegular icon, TimeSpan since, double value, string count, string now)
    {
        var job = new Job(owner, title, brief, icon, () => { }, DateTime.Now - since);
        owner.Add(job);
        job.Update(value, count, now);
        return job;
    }
}
