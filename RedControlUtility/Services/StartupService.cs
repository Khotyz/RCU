using Microsoft.Win32;
using Windows.ApplicationModel;

namespace RedControlUtility.Services;

public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "RedControlUtility";

    private const string TaskId = "RedControlUtilityStartup";

    private static StartupTask? GetTask() => Task.Run(async () => await StartupTask.GetAsync(TaskId)).GetAwaiter().GetResult();

    public static bool IsEnabled()
    {
        try
        {
            if (PackageService.IsPackaged)
            {
                var task = GetTask();
                return task != null && task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            }

            using var k = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return k?.GetValue(ValueName) is string;
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled, bool minimized)
    {
        try
        {
            if (PackageService.IsPackaged) return SetPackaged(enabled);

            using var k = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (k == null) return false;

            if (enabled)
            {
                string exe = Environment.ProcessPath ?? string.Empty;
                if (string.IsNullOrEmpty(exe)) return false;
                k.SetValue(ValueName, $"\"{exe}\"{(minimized ? " --minimized" : string.Empty)}", RegistryValueKind.String);
            }
            else
            {
                k.DeleteValue(ValueName, false);
            }

            return true;
        }
        catch (Exception ex)
        {
            LogService.Error($"StartupService: {ex.Message}");
            return false;
        }
    }

    private static bool SetPackaged(bool enabled)
    {
        var task = GetTask();
        if (task == null) return false;
        if (!enabled)
        {
            task.Disable();
            return true;
        }

        var state = Task.Run(async () => await task.RequestEnableAsync()).GetAwaiter().GetResult();
        if (state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy) return true;
        LogService.Warn($"StartupService: startup task state {state}");
        return false;
    }
}
