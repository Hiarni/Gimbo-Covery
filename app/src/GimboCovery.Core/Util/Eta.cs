namespace GimboCovery.Core.Util;

/// <summary>Zeiten zu einem laufenden Vorgang: vergangen, Rest (aus dem erledigten Anteil) und voraussichtliches Ende als Uhrzeit.</summary>
public sealed class Eta(DateTime? start = null)
{
    public DateTime Start { get; } = start ?? DateTime.Now;

    /// <summary>Erst ab 2 % und 3 Sekunden schätzen, davor springt die Zahl zu sehr.</summary>
    public TimeSpan? Remaining(double fraction, DateTime now)
    {
        var elapsed = (now - Start).TotalSeconds;
        return fraction is >= 0.02 and < 1 && elapsed >= 3 ? TimeSpan.FromSeconds(elapsed * (1 - fraction) / fraction) : null;
    }

    /// <summary>„25 % · seit 0:42 · noch etwa 2:06 · fertig gegen 14:35“.</summary>
    public string Text(double fraction, DateTime? now = null)
    {
        var n = now ?? DateTime.Now;
        var text = $"{Math.Clamp(fraction, 0, 1) * 100:0} % · " + L.T($"seit {Clock(n - Start)}", $"for {Clock(n - Start)}");
        return Remaining(fraction, n) is { } r
            ? text + L.T($" · noch etwa {Clock(r)} · fertig gegen {n + r:HH:mm}", $" · about {Clock(r)} left · done around {n + r:HH:mm}")
            : text + L.T(" · Restzeit wird berechnet …", " · estimating time left …");
    }

    public static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
}
