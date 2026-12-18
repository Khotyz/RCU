namespace RedControlUtility.Linux.App.Services;

public static class SingleInstance
{
    private static FileStream? _lock;

    public static bool Acquire()
    {
        try
        {
            string dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.GetTempPath();
            _lock = new FileStream(Path.Combine(dir, "rcu.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }
}
