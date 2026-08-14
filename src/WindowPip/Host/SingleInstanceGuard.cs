namespace WindowPip.Host;

/// <summary>
/// Ensures only one copy runs. Taken before anything registers a hotkey or a tray
/// icon -- otherwise a second launch produces a second tray icon and a
/// "hotkey already in use" message that is really the first instance being
/// reported as the conflict.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex? _mutex;

    private SingleInstanceGuard(Mutex? mutex, bool isPrimary)
    {
        _mutex = mutex;
        IsPrimary = isPrimary;
    }

    public bool IsPrimary { get; }

    public static SingleInstanceGuard Acquire(string name = "WindowPip.SingleInstance")
    {
        var mutex = new Mutex(initiallyOwned: true, $"Local\\{name}", out var createdNew);

        if (createdNew)
        {
            return new SingleInstanceGuard(mutex, isPrimary: true);
        }

        mutex.Dispose();
        return new SingleInstanceGuard(null, isPrimary: false);
    }

    public void Dispose()
    {
        if (_mutex is null)
        {
            return;
        }

        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not owned -- nothing to release.
        }

        _mutex.Dispose();
    }
}
