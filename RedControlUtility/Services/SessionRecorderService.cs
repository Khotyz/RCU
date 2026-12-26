using RedControlUtility.Models;

namespace RedControlUtility.Services;

public static class SessionRecorderService
{
    private const int KeepSessions = 10;
    private static bool _attached;
    private static bool _owns;

    public static string Dir => Path.Combine(AppPaths.LocalDir, "sessions");

    public static void Attach()
    {
        if (_attached) return;
        _attached = true;
        App.Engine.ActiveChanged += OnActiveChanged;
    }

    public static string? LatestReport()
    {
        try
        {
            if (!Directory.Exists(Dir)) return null;
            return new DirectoryInfo(Dir).GetFiles("*.html").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
        }
        catch
        {
            return null;
        }
    }

    private static void OnActiveChanged(AppProfile? profile)
    {
        try
        {
            if (profile != null)
            {
                if (!App.Settings.Current.RecordSessions || SensorRecorderService.IsRecording) return;
                Directory.CreateDirectory(Dir);
                string name = string.IsNullOrWhiteSpace(profile.Name) ? Path.GetFileNameWithoutExtension(profile.ExeName) : profile.Name;
                foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                _owns = SensorRecorderService.Start(Path.Combine(Dir, $"{DateTime.Now:yyyyMMdd-HHmm}-{name}.csv"));
                return;
            }

            if (!_owns) return;
            _owns = false;
            SensorRecorderService.Stop();
            Prune();
        }
        catch (Exception ex)
        {
            LogService.Warn($"Session recording: {ex.Message}");
        }
    }

    private static void Prune()
    {
        var csv = new DirectoryInfo(Dir).GetFiles("*.csv").OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeepSessions);
        foreach (var f in csv)
        {
            try
            {
                f.Delete();
                string html = Path.ChangeExtension(f.FullName, ".html");
                if (File.Exists(html)) File.Delete(html);
            }
            catch
            {
            }
        }
    }
}
