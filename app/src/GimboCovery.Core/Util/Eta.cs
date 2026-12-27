namespace GimboCovery.Core.Util;

/// <summary>Restzeit aus dem erledigten Anteil.</summary>
public sealed class Eta(DateTime? start = null)
{
    public DateTime Start { get; } = start ?? DateTime.Now;

    /// <summary>Erst ab 2 % und 3 Sekunden schätzen, davor springt die Zahl zu sehr.</summary>
    public TimeSpan? Remaining(double fraction, DateTime now)
    {
        var elapsed = (now - Start).TotalSeconds;
        return fraction is >= 0.02 and < 1 && elapsed >= 3 ? TimeSpan.FromSeconds(elapsed * (1 - fraction) / fraction) : null;
    }

    public static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
}
