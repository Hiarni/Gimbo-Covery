using CommunityToolkit.Mvvm.Input;
using GimboCovery.Core.Util;

namespace GimboCovery.App.ViewModels;

public sealed partial class MainViewModel
{
    public IReadOnlyList<SourceRow> HomeDrives => [.. Sources.Where(s => s.Kind == SourceKind.Volume && s.Root is not null).Take(4)];
    public int DriveCount => Sources.Count(s => s.Kind == SourceKind.Disk);

    /// <summary>Ring der Übersicht: Anteil guter Chancen, während etwas läuft der Fortschritt.</summary>
    public double RingFraction => CurrentJob?.Value ?? GoodShare;
    public string RingCaps => (CurrentJob?.Short ?? L.T("Rettbar", "Recoverable")).ToUpper(L.Culture);
    public string RingValue => CurrentJob?.Percent ?? (HasFound ? GoodText : "–");
    public string RingText => CurrentJob is { } j ? j.Count
        : HasFound ? L.T($"{GoodShare * 100:0} % von {FoundText} Funden", $"{GoodShare * 100:0} % of {FoundText} found")
        : L.T("Noch keine Suche", "No scan yet");

    private void Ring()
    {
        OnPropertyChanged(nameof(RingFraction));
        OnPropertyChanged(nameof(RingCaps));
        OnPropertyChanged(nameof(RingValue));
        OnPropertyChanged(nameof(RingText));
    }

    [RelayCommand]
    private void ChooseDrive(SourceRow drive)
    {
        Source = drive;
        Page = "drives";
    }
}
