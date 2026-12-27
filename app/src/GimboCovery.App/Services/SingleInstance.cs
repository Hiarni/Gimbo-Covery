using System.Runtime.InteropServices;

namespace GimboCovery.App.Services;

/// <summary>Ein zweiter Start holt das laufende Fenster nach vorn und beendet sich.</summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\GimboCovery.Instanz";
    private const string ShowName = @"Local\GimboCovery.Anzeigen";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle? _show;
    private readonly bool _owner;
    private RegisteredWaitHandle? _wait;

    /// <param name="wait">Nach einem Update beendet sich die alte Instanz gerade noch.</param>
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
        // Windows lässt nur den Prozess nach vorn, der gerade gestartet wurde; der gibt das Recht hier weiter
        AllowSetForegroundWindow(-1);
        try { _show?.Set(); } catch { }
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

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
