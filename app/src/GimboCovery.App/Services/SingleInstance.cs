namespace GimboCovery.App.Services;

/// <summary>Nur ein Programm gleichzeitig. Ein zweiter Start holt das laufende Fenster nach vorn und beendet sich.</summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\GimboCovery.Instanz";
    private const string ShowName = @"Local\GimboCovery.Anzeigen";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle? _show;
    private readonly bool _owner;
    private RegisteredWaitHandle? _wait;

    /// <param name="wait">Wie lange auf eine noch laufende Instanz warten (nach einem Update beendet sich die alte gerade).</param>
    public SingleInstance(TimeSpan wait = default)
    {
        _mutex = new Mutex(false, MutexName);
        try
        {
            _owner = _mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            _owner = true;
        }
        try
        {
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        }
        catch
        {
            // ohne Benachrichtigung weiter
        }
    }

    public bool IsFirst => _owner;

    public void SignalFirst()
    {
        try { _show?.Set(); } catch { }
    }

    public void OnShow(Action show)
    {
        if (_show != null) _wait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _show?.Dispose();
        if (_owner)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }
        _mutex.Dispose();
    }
}
