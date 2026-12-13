using System.Text.Json;

namespace RedControlUtility.Services;

public static class ShaderCacheSessionService
{
    private const int MaxSessions = 30;
    private static readonly TimeSpan Tail = TimeSpan.FromSeconds(45);
    private static readonly object Gate = new();
    private static readonly Dictionary<string, DateTime> Open = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, List<long[]>>? _sessions;
    private static Dictionary<string, HashSet<string>>? _keys;
    private static readonly Dictionary<string, CancellationTokenSource> Watchers = new(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, HashSet<string>> Keys
    {
        get
        {
            if (_keys != null) return _keys;
            Dictionary<string, HashSet<string>>? loaded = null;
            try
            {
                if (File.Exists(AppPaths.ShaderKeysFile))
                    loaded = JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(File.ReadAllText(AppPaths.ShaderKeysFile));
            }
            catch (Exception ex)
            {
                LogService.Warn($"Shader keys: {ex.Message}");
            }

            _keys = new Dictionary<string, HashSet<string>>(loaded ?? new(), StringComparer.OrdinalIgnoreCase);
            return _keys;
        }
    }

    private static void Learn(string exeName)
    {
        HashSet<string> known;
        lock (Gate) known = Keys.TryGetValue(exeName, out var set) ? new HashSet<string>(set) : new HashSet<string>();
        var found = ShaderCacheOwnerService.KeysHeldBy(exeName, known);
        if (found.Count == 0) return;
        lock (Gate)
        {
            if (!Keys.TryGetValue(exeName, out var set))
            {
                set = new HashSet<string>();
                Keys[exeName] = set;
            }

            foreach (string k in found) set.Add(k);
            SaveKeys();
        }

        LogService.Info($"Shader cache owners: {exeName} holds {found.Count} new cache id(s)");
    }

    private static async Task Watch(string exeName, CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), token);
            int[] waits = { 60, 300 };
            int pass = 0;
            while (!token.IsCancellationRequested)
            {
                await Task.Run(() => Learn(exeName), token);
                await Task.Delay(TimeSpan.FromSeconds(waits[Math.Min(pass++, waits.Length - 1)]), token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LogService.Warn($"Shader cache owners: {ex.Message}");
        }
    }

    private static Dictionary<string, List<long[]>> Sessions
    {
        get
        {
            if (_sessions != null) return _sessions;
            try
            {
                _sessions = File.Exists(AppPaths.ShaderSessionsFile)
                    ? JsonSerializer.Deserialize<Dictionary<string, List<long[]>>>(File.ReadAllText(AppPaths.ShaderSessionsFile))
                    : null;
            }
            catch (Exception ex)
            {
                LogService.Warn($"Shader sessions: {ex.Message}");
            }

            _sessions = new Dictionary<string, List<long[]>>(_sessions ?? new(), StringComparer.OrdinalIgnoreCase);
            return _sessions;
        }
    }

    public static void Begin(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return;
        lock (Gate)
        {
            Open[exeName] = DateTime.UtcNow;
            if (Watchers.Remove(exeName, out var old)) old.Cancel();
            var cts = new CancellationTokenSource();
            Watchers[exeName] = cts;
            _ = Watch(exeName, cts.Token);
        }
    }

    public static void End(string? exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return;
        lock (Gate)
        {
            if (Watchers.Remove(exeName, out var cts)) cts.Cancel();
            if (!Open.Remove(exeName, out var start)) return;
            if (!Sessions.TryGetValue(exeName, out var list))
            {
                list = new List<long[]>();
                Sessions[exeName] = list;
            }

            list.Add(new[] { start.Ticks, DateTime.UtcNow.Ticks });
            if (list.Count > MaxSessions) list.RemoveRange(0, list.Count - MaxSessions);
            Save();
        }
    }

    public static bool HasSessions(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return false;
        lock (Gate) return Open.ContainsKey(exeName) || Sessions.TryGetValue(exeName, out var list) && list.Count > 0 || Keys.ContainsKey(exeName);
    }

    private static (HashSet<string> Keys, List<(DateTime From, DateTime To)> Windows) Snapshot(string exeName)
    {
        List<(DateTime From, DateTime To)> windows = new();
        HashSet<string> keys = new();
        lock (Gate)
        {
            if (Keys.TryGetValue(exeName, out var owned)) keys = new HashSet<string>(owned);
            if (Sessions.TryGetValue(exeName, out var list))
                foreach (var w in list) windows.Add((new DateTime(w[0], DateTimeKind.Utc), new DateTime(w[1], DateTimeKind.Utc) + Tail));
            if (Open.TryGetValue(exeName, out var openStart)) windows.Add((openStart, DateTime.UtcNow + Tail));
        }

        keys.Add(ShaderCacheOwnerService.NameKey(exeName));
        keys.Add(ShaderCacheOwnerService.NameKey(exeName.ToLowerInvariant()));
        return (keys, windows);
    }

    public static long SizeBytes(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return 0;
        var (keys, windows) = Snapshot(exeName);
        return ShaderCacheService.SizeWhere(f =>
        {
            if (keys.Contains(ShaderCacheService.KeyOf(f.FullName))) return true;
            DateTime t = f.LastWriteTimeUtc;
            return windows.Any(w => t >= w.From && t <= w.To);
        });
    }

    public static (int Files, long Bytes) Clear(string exeName)
    {
        List<(DateTime From, DateTime To)> windows = new();
        HashSet<string> keys = new();
        bool running;
        lock (Gate)
        {
            running = Open.ContainsKey(exeName);
        }

        if (running) Learn(exeName);
        lock (Gate)
        {
            if (Keys.TryGetValue(exeName, out var owned)) keys = new HashSet<string>(owned);
            if (Sessions.TryGetValue(exeName, out var list))
                foreach (var w in list) windows.Add((new DateTime(w[0], DateTimeKind.Utc), new DateTime(w[1], DateTimeKind.Utc) + Tail));
            if (Open.TryGetValue(exeName, out var openStart)) windows.Add((openStart, DateTime.UtcNow + Tail));
        }

        keys.Add(ShaderCacheOwnerService.NameKey(exeName));
        keys.Add(ShaderCacheOwnerService.NameKey(exeName.ToLowerInvariant()));
        var result = ShaderCacheService.DeleteWhere(f =>
        {
            if (keys.Contains(ShaderCacheService.KeyOf(f.FullName))) return true;
            DateTime t = f.LastWriteTimeUtc;
            return windows.Any(w => t >= w.From && t <= w.To);
        });

        lock (Gate)
        {
            if (Sessions.Remove(exeName)) Save();
        }

        return result;
    }

    private static void SaveKeys()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.ShaderKeysFile)!);
            File.WriteAllText(AppPaths.ShaderKeysFile, JsonSerializer.Serialize(Keys));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Shader keys: {ex.Message}");
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.ShaderSessionsFile)!);
            File.WriteAllText(AppPaths.ShaderSessionsFile, JsonSerializer.Serialize(Sessions));
        }
        catch (Exception ex)
        {
            LogService.Warn($"Shader sessions: {ex.Message}");
        }
    }
}
