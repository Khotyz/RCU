namespace RedControlUtility.Services;

public static class SingleInstance
{
    private const string MutexName = "Local\\RedControlUtility.Instance";
    private const string ShowName = "Local\\RedControlUtility.Show";
    private static Mutex? _mutex;
    private static EventWaitHandle? _show;

    public static bool Acquire(int waitMs = 1500)
    {
        try
        {
            _mutex = new Mutex(false, MutexName);
            bool owned;
            try
            {
                owned = _mutex.WaitOne(waitMs);
            }
            catch (AbandonedMutexException)
            {
                owned = true;
            }

            if (owned) _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
            return owned;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Single instance: {ex.Message}");
            return true;
        }
    }

    public static void NotifyExisting()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(ShowName);
            ev.Set();
        }
        catch
        {
        }
    }

    public static void Listen(Action onShow)
    {
        var ev = _show;
        if (ev == null) return;
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    ev.WaitOne();
                    onShow();
                }
                catch
                {
                    return;
                }
            }
        })
        { IsBackground = true, Name = "RCU-Single" };
        t.Start();
    }
}
