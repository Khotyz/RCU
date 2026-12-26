namespace RedControlUtility.Services;

public static class FactoryResetService
{
    public static void Run()
    {
        SettingsService.Frozen = true;
        try
        {
            App.Engine.DeactivateNow();
        }
        catch (Exception ex)
        {
            LogService.Warn($"Factory reset engine: {ex.Message}");
        }

        try
        {
            if (App.Hardware.Caps.Tuning.AnyTuning) App.Hardware.ResetTuningToFactory();
        }
        catch (Exception ex)
        {
            LogService.Warn($"Factory reset tuning: {ex.Message}");
        }

        try
        {
            StartupService.SetEnabled(false, false);
        }
        catch (Exception ex)
        {
            LogService.Warn($"Factory reset startup: {ex.Message}");
        }

        foreach (string file in new[] { AppPaths.SettingsFile, AppPaths.ProfileFile, AppPaths.PendingFlag, AppPaths.BaselineFile, AppPaths.UvTestFile, AppPaths.DriverCheckFile, AppPaths.ShaderSessionsFile, AppPaths.FsrCacheFile, AppPaths.ShaderKeysFile, AppPaths.AppliesLog })
            TryDelete(file, false);
        TryDelete(AppPaths.ProfilesDir, true);
        TryDelete(AppPaths.ThemesDir, true);
        TryDelete(SessionRecorderService.Dir, true);
        AppliesLogService.Record("factory reset", string.Empty, "ok");
    }

    private static void TryDelete(string path, bool directory)
    {
        try
        {
            if (directory)
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Factory reset {Path.GetFileName(path)}: {ex.Message}");
        }
    }
}
