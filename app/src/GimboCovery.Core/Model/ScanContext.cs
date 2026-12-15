namespace GimboCovery.Core.Model;

/// <summary>Was eine Suche braucht: wohin Funde gehen, Fortschritt, Abbruch. Funde und Fortschritt kommen aus dem Suchthread.</summary>
public sealed class ScanContext(Action<FoundFile> found, CancellationToken token = default, Action<double, string>? progress = null)
{
    private long _count;

    public CancellationToken Token { get; } = token;
    public long Count => Interlocked.Read(ref _count);

    public void Add(FoundFile f)
    {
        Interlocked.Increment(ref _count);
        found(f);
    }

    /// <summary>Anteil 0…1 und was gerade läuft („Liest die MFT“).</summary>
    public void Report(double fraction, string stage) => progress?.Invoke(Math.Clamp(fraction, 0, 1), stage);
}
