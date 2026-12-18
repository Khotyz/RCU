using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux.App.Services;

public sealed class GameWatcher
{
    private Timer? _timer;
    private int _busy;
    private AppProfile? _active;
    private int? _restoredPower;

    public AppProfile? Active => _active;

    public event Action? Changed;

    public void Start()
    {
        _timer ??= new Timer(_ => Tick(), null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5));
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public static IEnumerable<string> ProcessNames(string pid)
    {
        string root = "/proc/" + pid;
        string comm = Sysfs.Read(Path.Combine(root, "comm")) ?? string.Empty;
        if (comm.Length > 0) yield return comm.Trim();
        string cmd;
        try { cmd = File.ReadAllText(Path.Combine(root, "cmdline")); }
        catch { yield break; }
        if (cmd.Length == 0) yield break;
        string[] args = cmd.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            bool exe = a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".x86_64", StringComparison.OrdinalIgnoreCase);
            if (i > 1 && !exe) continue;
            int cut = Math.Max(a.LastIndexOf('/'), a.LastIndexOf('\\'));
            yield return cut >= 0 ? a[(cut + 1)..] : a;
        }
    }

    public static bool Matches(AppProfile app, IReadOnlyCollection<string> names)
    {
        string exe = app.ExeName;
        if (string.IsNullOrEmpty(exe)) return false;
        foreach (string n in names)
        {
            if (string.Equals(n, exe, StringComparison.OrdinalIgnoreCase)) return true;
            if (n.Length == 15 && exe.Length > 15 && exe.StartsWith(n, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    public static AppProfile? FindRunning(IEnumerable<AppProfile> apps)
    {
        var list = apps.Where(a => a.Enabled && !string.IsNullOrEmpty(a.ExeName)).ToList();
        if (list.Count == 0) return null;
        foreach (string dir in Directory.EnumerateDirectories("/proc"))
        {
            string pid = Path.GetFileName(dir);
            if (pid.Length == 0 || !char.IsDigit(pid[0])) continue;
            var names = ProcessNames(pid).ToList();
            if (names.Count == 0) continue;
            var hit = list.FirstOrDefault(a => Matches(a, names));
            if (hit != null) return hit;
        }

        return null;
    }

    private void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var settings = Backend.Settings.Current;
            AppProfile? found = settings.PerAppProfilesEnabled ? FindRunning(Backend.Store.Current.Apps) : null;
            if (ReferenceEquals(found, _active) || (found != null && _active != null && found.ExecutablePath == _active.ExecutablePath)) return;
            var previous = _active;
            _active = found;
            if (previous != null) End(previous);
            if (found != null) Begin(found);
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            LogService.Warn($"Game watcher: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    private void Begin(AppProfile app)
    {
        LogService.Info($"Profile active for {app.Name}");
        RunCommand(app.RunOnStart);
        if (app.PowerLimitPercent is int p && Backend.Caps.PowerSupported)
        {
            _restoredPower = Backend.Store.Current.Tuning.PowerLimitPercent ?? 0;
            var t = new TuningSettings { PowerLimitPercent = p };
            _ = Backend.ApplyAsync(t, false);
        }
    }

    private void End(AppProfile app)
    {
        LogService.Info($"Profile ended for {app.Name}");
        RunCommand(app.RunOnExit);
        if (_restoredPower is int p)
        {
            _restoredPower = null;
            _ = Backend.ApplyAsync(new TuningSettings { PowerLimitPercent = p }, false);
        }
    }

    public static void RunCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("/bin/sh") { UseShellExecute = false };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(command);
            System.Diagnostics.Process.Start(psi);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Command failed: {ex.Message}");
        }
    }
}
