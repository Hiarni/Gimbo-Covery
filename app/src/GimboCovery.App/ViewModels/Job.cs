using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Util;
using Wpf.Ui.Controls;

namespace GimboCovery.App.ViewModels;

/// <summary>
/// Ein laufender Vorgang (Umwandeln, Cover, Taggen, Speichern, Umbenennen, Updates) für die gemeinsame Fortschrittskarte:
/// Prozent, Stand, vergangene Zeit, Restzeit, Ende, Tempo bzw. Treffer und was gerade dran ist; die Zeiten laufen jede Sekunde mit.
/// </summary>
public sealed partial class Job : ObservableObject
{
    private readonly ObservableCollection<Job> _owner;
    private readonly Action? _cancel;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Eta _eta;

    [ObservableProperty] private double _value;
    [ObservableProperty] private string _count = "";
    [ObservableProperty] private string _now = "";
    [ObservableProperty] private string _extraLabel = "";
    [ObservableProperty] private string _extra = "";
    [ObservableProperty] private string _elapsed = "0:00";
    [ObservableProperty] private string _remaining = "";
    [ObservableProperty] private string _endsAt = "–";
    [ObservableProperty] private bool _cancelling;
    /// <summary>Läuft schon ein paar Sekunden: erst dann lohnen Restzeit und Kennzahlen (kurze Vorgänge zeigen nur den Balken).</summary>
    [ObservableProperty] private bool _isLong;

    public string Title { get; }
    public SymbolRegular Icon { get; }
    public bool CanCancel => _cancel is not null;
    public string Percent => $"{Math.Clamp(Value, 0, 1) * 100:0} %";
    public bool HasExtra => Extra.Length > 0;
    public bool HasNow => Now.Length > 0;

    private Job(ObservableCollection<Job> owner, string title, SymbolRegular icon, Action? cancel, DateTime? start = null)
    {
        (_owner, Title, Icon, _cancel, _eta) = (owner, title, icon, cancel, new Eta(start));
        _timer.Tick += (_, _) => Tick();
        Tick();
    }

    /// <summary>Neuer Vorgang in <paramref name="owner"/> (alle Seiten zeigen die Liste); <see cref="End"/> nimmt ihn wieder heraus.</summary>
    public static Job Start(ObservableCollection<Job> owner, string title, SymbolRegular icon, Action? cancel = null)
    {
        var job = new Job(owner, title, icon, cancel);
        owner.Add(job);
        job._timer.Start();
        return job;
    }

    /// <summary>Stand setzen: Anteil 0…1, „3 von 12“, was gerade dran ist.</summary>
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
        _owner.Remove(this);
    }

    [RelayCommand]
    private void Cancel()
    {
        Cancelling = true;
        _cancel?.Invoke();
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
            Remaining = L.T($"etwa {Eta.Clock(r)}", $"about {Eta.Clock(r)}");
            EndsAt = $"{n + r:HH:mm}";
        }
        else
        {
            Remaining = Value >= 1 ? "0:00" : L.T("wird berechnet …", "estimating …");
            EndsAt = "–";
        }
    }

    /// <summary>Nur für Bildschirmfotos: als liefe der Vorgang schon <paramref name="since"/>.</summary>
    public static Job Demo(ObservableCollection<Job> owner, string title, SymbolRegular icon, TimeSpan since, double value, string count, string now)
    {
        var job = new Job(owner, title, icon, () => { }, DateTime.Now - since);
        owner.Add(job);
        job.Update(value, count, now);
        return job;
    }
}
