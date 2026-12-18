using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility;

public partial class App : Application
{
    public static SettingsService Settings { get; } = new();
    public static HardwareService Hardware { get; } = new();
    public static DisplayColorService DisplayColor { get; } = new();
    public static ProfileManager Profiles { get; } = new();
    public static LocalizationService Localization { get; } = new();
    public static SensorService Sensors { get; private set; } = null!;
    public static AppProfileEngine Engine { get; private set; } = null!;
    public static StabilityWatchdog Stability { get; } = new();
    public static DisplayPersistenceService DisplayPersistence { get; } = new();
    public static TuningPersistenceService TuningPersistence { get; } = new();
    public static OverheatMonitor Overheat { get; } = new();
    public static PowerSourceService PowerSource { get; } = new();
    public static UtilityProfile CurrentProfile { get; set; } = new();
    public static Window? MainWindowInstance { get; private set; }
    public static ProfileLibraryService Library { get; } = new();
    public static bool RecoveredFromCrash { get; private set; }
    public static bool SafeMode { get; private set; }
    public static bool ArchMismatchPending { get; private set; }
    public static GpuArchitecture LoadedArchitecture { get; private set; }
    public static string LoadedGpuModel { get; private set; } = string.Empty;
    public static event Action? ArchResolved;
    public static event Action? ModeChanged;
    public static void RaiseModeChanged() => ModeChanged?.Invoke();

    public App()
    {
        TaskbarIdentity.SetProcessId();
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            LogService.Error($"Unhandled exception: {e.Exception}");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogService.Error($"Fatal exception: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogService.Error($"Task exception: {e.Exception}");
            e.SetObserved();
        };

        Settings.Load();
        var s = Settings.Current;
        Localization.LoadLanguage(string.IsNullOrEmpty(s.Language) ? LocalizationService.DetectSystemLanguage() : s.Language);

        string[] startArgs = Environment.GetCommandLineArgs();
        SafeMode = startArgs.Any(a => string.Equals(a, "--safe", StringComparison.OrdinalIgnoreCase));
        bool oneShot = startArgs.Any(a => string.Equals(a, "--apply", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--launch", StringComparison.OrdinalIgnoreCase)) || CliService.IsCli(startArgs);
        if (!oneShot && !SingleInstance.Acquire(startArgs.Any(a => string.Equals(a, "--restarted", StringComparison.OrdinalIgnoreCase)) ? 10000 : 1500))
        {
            SingleInstance.NotifyExisting();
            Environment.Exit(0);
        }

        Hardware.Initialize(s.Backend, s.GpuIndex);
        Sensors = new SensorService(Hardware);

        var loaded = Profiles.LoadProfile(AppPaths.ProfileFile);
        CurrentProfile = loaded ?? new UtilityProfile();
        var currentArch = Hardware.CurrentGpu.Architecture;
        ArchMismatchPending = loaded != null && loaded.Architecture != GpuArchitecture.Unknown && currentArch != GpuArchitecture.Unknown && loaded.Architecture != currentArch;
        LoadedArchitecture = CurrentProfile.Architecture;
        LoadedGpuModel = CurrentProfile.GpuModel;
        if (!ArchMismatchPending)
        {
            CurrentProfile.GpuModel = Hardware.CurrentGpu.Name;
            CurrentProfile.Architecture = currentArch;
        }

        Engine = new AppProfileEngine(Hardware, () => CurrentProfile.Apps, () => CurrentProfile.GlobalGame);
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        string[] cmd = Environment.GetCommandLineArgs();

        RecoveredFromCrash = File.Exists(AppPaths.PendingFlag);
        if (RecoveredFromCrash) LogService.Warn("Pending tuning marker found: skipping automatic apply.");

        if (CliService.IsCli(cmd))
        {
            int code = 1;
            try
            {
                code = await CliService.RunAsync(cmd);
            }
            catch (Exception ex)
            {
                LogService.Error($"CLI: {ex.Message}");
            }

            try
            {
                Hardware.Dispose();
            }
            catch (Exception)
            {
            }

            Environment.Exit(code);
            return;
        }

        int applyIdx = Array.FindIndex(cmd, a => string.Equals(a, "--apply", StringComparison.OrdinalIgnoreCase));
        if (applyIdx >= 0 && applyIdx + 1 < cmd.Length)
        {
            var profile = await Profiles.LoadProfileAsync(cmd[applyIdx + 1]);
            if (profile != null && !RecoveredFromCrash)
            {
                var report = ApplyProfile(profile);
                LogService.Info($"--apply: {report.Summary}");
            }

            Hardware.Dispose();
            Application.Current.Exit();
            return;
        }

        int launchIdx = Array.FindIndex(cmd, a => string.Equals(a, "--launch", StringComparison.OrdinalIgnoreCase));
        if (launchIdx >= 0 && launchIdx + 1 < cmd.Length)
        {
            await Task.Run(() => RunLaunchMode(cmd[launchIdx + 1], cmd.Skip(launchIdx + 2).ToArray()));
            Hardware.Dispose();
            Application.Current.Exit();
            return;
        }

        try { File.Delete(AppPaths.PendingFlag); } catch { }
        MainWindowInstance = new MainWindow();
        SingleInstance.Listen(() => MainWindowInstance?.DispatcherQueue.TryEnqueue(() => (MainWindowInstance as MainWindow)?.BringToFront()));
        if (MainWindowInstance is MainWindow themed) ThemeService.Apply(themed);
        MainWindowInstance.Closed += (_, _) =>
        {
            try
            {
                Stability.Stop();
                DisplayPersistence.Stop();
                TuningPersistence.Stop();
                Overheat.Stop();
                Engine.Stop();
                SensorRecorderService.Stop();
                Sensors.Stop();
                SaveCurrentProfile();
                Settings.Save();
            }
            catch (Exception ex)
            {
                LogService.Error($"Shutdown: {ex.Message}");
            }
            finally
            {
                Hardware.Dispose();
            }
        };

        if (!SafeMode) FsrCompatService.WarmUp();

        bool minimized = !SafeMode && (cmd.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)) || Settings.Current.StartMinimized && (cmd.Any(a => string.Equals(a, "--startup", StringComparison.OrdinalIgnoreCase)) || PackageService.StartedByStartupTask()));
        if (minimized && !RecoveredFromCrash && MainWindowInstance is MainWindow mw)
        {
            if (Settings.Current.MinimizeToTray) mw.StartHidden();
            else mw.StartMinimized();
        }
        else
        {
            MainWindowInstance.Activate();
        }

        if (!SafeMode) RestartEngine();
        Stability.Unstable += OnGpuUnstable;
        Stability.Start();
        Overheat.Start();
        PowerSource.Apply();

        bool checkApp = Settings.Current.CheckForUpdates && !PackageService.IsPackaged;
        bool checkDriver = Settings.Current.CheckDriverUpdates;
        if (checkApp || checkDriver)
        {
            _ = Task.Run(async () =>
            {
                if (checkApp) await UpdateService.CheckAsync();
                if (checkDriver) await DriverCheckService.CheckAsync();
                TrimIfHidden();
            });
        }

        if (SafeMode)
        {
            LogService.Warn("Safe mode: startup apply, persistence and per-app engine skipped.");
            AppliesLogService.Record("safe mode", "none", "skipped");
            TrimIfHidden();
            return;
        }

        bool persist = true;
        if (!RecoveredFromCrash && !ArchMismatchPending)
        {
            persist = await StartupApplyAsync();
        }
        else if (ArchMismatchPending)
        {
            LogService.Warn($"Saved profile architecture {LoadedArchitecture} differs from the current GPU {Hardware.CurrentGpu.Architecture}: waiting for the user.");
        }

        TrimIfHidden();
        _ = Task.Run(() => DisplayPersistence.Reapply(true));
        DisplayPersistence.Start();
        if (persist) TuningPersistence.Start();
        else LogService.Info("Tuning persistence stopped until the next restart.");
    }

    private static async Task<bool> StartupApplyAsync()
    {
        var profile = CurrentProfile;
        string current = Hardware.CurrentGpu.DriverVersion ?? string.Empty;
        string last = Settings.Current.LastKnownDriverVersion ?? string.Empty;
        bool driverChanged = current.Length > 0 && last.Length > 0 && !string.Equals(current, last, StringComparison.OrdinalIgnoreCase) && profile.Tuning.HasValues();
        if (current.Length > 0 && !string.Equals(current, last, StringComparison.OrdinalIgnoreCase))
        {
            Settings.Current.LastKnownDriverVersion = current;
            Settings.Save();
        }

        await Task.Run(() => { if (Hardware.Caps.Tuning.AnyTuning) Hardware.ReadTuning(); });

        if (driverChanged)
        {
            LogService.Info($"Driver changed from {last} to {current}.");
            bool yes = MainWindowInstance is MainWindow w &&
                       await w.AskWhenReadyAsync(UiHelper.L("DriverUpdated.Title"), UiHelper.L("DriverUpdated.Text", last, current), UiHelper.L("Common.Yes"), UiHelper.L("Common.No"));
            if (!yes)
            {
                AppliesLogService.Record("driver update", $"{last} -> {current}", "profile not reapplied");
                return false;
            }
        }

        var report = await Task.Run(() => ApplyProfile(profile, driverChanged ? "driver update reapply" : "startup"));
        LogService.Info($"Startup apply: {report.Summary}");
        return true;
    }

    public static void ResolveArchitecture(string choice)
    {
        if (!ArchMismatchPending) return;
        var gpu = Hardware.CurrentGpu;
        string oldName = LoadedArchitecture.ToString().ToLowerInvariant();
        try
        {
            if (choice == "keep")
            {
                string backup = Path.Combine(AppPaths.DataDir, $"profile.{oldName}.json");
                File.Copy(AppPaths.ProfileFile, backup, true);
                CurrentProfile = new UtilityProfile();
                AppliesLogService.Record("profile architecture", $"kept as profile.{oldName}.json", "new profile");
            }
            else if (choice == "reset")
            {
                CurrentProfile.Tuning = new TuningSettings();
                AppliesLogService.Record("profile architecture", "tuning cleared", "apps kept");
            }
            else
            {
                AppliesLogService.Record("profile architecture", $"{oldName} -> {gpu.Architecture}", "applying anyway");
            }

            CurrentProfile.GpuModel = gpu.Name;
            CurrentProfile.Architecture = gpu.Architecture;
            ArchMismatchPending = false;
            SaveCurrentProfile();
        }
        catch (Exception ex)
        {
            LogService.Error($"Resolve architecture: {ex.Message}");
            ArchMismatchPending = false;
        }

        ArchResolved?.Invoke();
        if (choice == "apply") _ = Task.Run(() => ApplyProfile(CurrentProfile, "architecture apply anyway"));
        RestartEngine();
    }

    public static void TrimIfHidden()
    {
        try
        {
            MainWindowInstance?.DispatcherQueue.TryEnqueue(() =>
            {
                if (MainWindowInstance?.AppWindow.IsVisible != true) MemoryService.Trim();
            });
        }
        catch
        {
        }
    }

    private static void OnGpuUnstable(string what)
    {
        try
        {
            LogService.Warn($"GPU instability detected ({what}).");
            if (UndervoltTestService.NotifyInstability(what)) return;
            if (!Settings.Current.AutoResetOnInstability) return;
            bool hadTuning = CurrentProfile.Tuning.HasValues();
            if (!hadTuning) return;

            Hardware.Initialize(Settings.Current.Backend, Settings.Current.GpuIndex);
            var r = Hardware.ResetTuningToFactory();
            bool ok = r.Succeeded();
            LogService.Warn($"Automatic tuning reset: {r.Describe()}");

            CurrentProfile.Tuning = new TuningSettings();
            SaveCurrentProfile();

            MainWindowInstance?.DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    var items = new List<OverlayItem> { new(UiHelper.L(ok ? "Notify.UnstableReset" : "Notify.UnstableKept"), what, ok) };
                    OverlayService.Shared.Show(UiHelper.L("Notify.Unstable"), items, Math.Max(6, Settings.Current.OverlaySeconds), Settings.Current.OverlayCorner);
                }
                catch (Exception ex)
                {
                    LogService.Error($"Overlay de instabilidade: {ex.Message}");
                }
            });
        }
        catch (Exception ex)
        {
            LogService.Error($"OnGpuUnstable: {ex.Message}");
        }
    }

    public static void RestartEngine()
    {
        bool want = !SafeMode && !ArchMismatchPending && Settings.Current.PerAppProfilesEnabled && Hardware.AdlxAvailable && CurrentProfile.Apps.Any(a => a.Enabled);
        if (want && !Engine.IsRunning) Engine.Start();
        else if (!want && Engine.IsRunning) Engine.Stop();
    }

    public static ApplyReport ApplyProfile(UtilityProfile p, string operation = "profile")
    {
        var all = new ApplyReport();

        if (!p.Graphics.IsEmpty)
        {
            foreach (var i in Hardware.ApplyGraphics(p.Graphics).Items) all.Items.Add(i);
        }

        var t = p.Tuning;
        if (t.HasValues() && Hardware.Caps.Tuning.AnyTuning)
        {
            foreach (var i in Hardware.ApplyTuning(t, operation).Items) all.Items.Add(i);
        }

        try
        {
            DisplayPersistenceService.ApplyColor(p);
        }
        catch (Exception ex)
        {
            LogService.Error($"Color: {ex.Message}");
            all.Add("Color profile", AdlxResult.Fail);
        }

        return all;
    }

    public static async Task<ApplyReport> SwitchProfileAsync(string id)
    {
        if (ArchMismatchPending)
        {
            ArchMismatchPending = false;
            ArchResolved?.Invoke();
        }

        var target = Library.Activate(id);
        if (target == null) return new ApplyReport();
        if (target.Architecture == GpuArchitecture.Unknown || target.GpuModel.Length == 0)
        {
            target.Architecture = Hardware.CurrentGpu.Architecture;
            target.GpuModel = Hardware.CurrentGpu.Name;
            SaveCurrentProfile();
        }

        AppliesLogService.Record("profile switch", target.ProfileName, "activated");
        RestartEngine();
        return await Task.Run(() =>
        {
            if (!target.Tuning.HasValues() && Hardware.Caps.Tuning.AnyTuning)
            {
                var reset = Hardware.ResetTuningToFactory();
                var report = ApplyProfile(target, "profile switch");
                report.Add("Tuning", reset);
                return report;
            }

            return ApplyProfile(target, "profile switch");
        });
    }

    public static UtilityProfile CaptureProfile()
    {
        var p = CurrentProfile;
        p.GpuModel = Hardware.CurrentGpu.Name;
        p.Architecture = Hardware.CurrentGpu.Architecture;
        if (Hardware.AdlxAvailable) p.Graphics = Hardware.ReadGraphics();
        if (Hardware.Caps.Tuning.AnyTuning) p.Tuning = Hardware.ReadTuning();

        return p;
    }

    public static void SaveCurrentProfile()
    {
        if (SettingsService.Frozen) return;
        try
        {
            AtomicFile.Write(AppPaths.ProfileFile, System.Text.Json.JsonSerializer.Serialize(CurrentProfile, Json.Options));
        }
        catch (Exception ex)
        {
            LogService.Error($"Save profile: {ex.Message}");
        }
    }

    private static void RunLaunchMode(string exePath, string[] gameArgs)
    {
        try
        {
            string full = Path.GetFullPath(exePath);
            string name = Path.GetFileNameWithoutExtension(full);
            var profile = CurrentProfile.Apps.FirstOrDefault(a => a.Enabled &&
                (string.Equals(a.ExecutablePath, full, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(a.ExeName, Path.GetFileName(full), StringComparison.OrdinalIgnoreCase)));

            if (profile != null && Hardware.AdlxAvailable) Engine.ActivateNow(profile);
            else LogService.Info($"--launch: no profile/ADLX for {full}, just launching.");

            var psi = new System.Diagnostics.ProcessStartInfo(full)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(full) ?? string.Empty,
                Arguments = string.Join(' ', gameArgs.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))
            };
            using var proc = System.Diagnostics.Process.Start(psi);
            proc?.WaitForExit();

            using var gate = new ManualResetEventSlim(false);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var limit = TimeSpan.FromSeconds(30);
            gate.Wait(5000);
            while (clock.Elapsed < limit)
            {
                var running = FindRunning(name, full);
                if (running == null)
                {
                    gate.Wait(2000);
                    continue;
                }

                using (running)
                {
                    try
                    {
                        using var exited = new ManualResetEventSlim(false);
                        running.EnableRaisingEvents = true;
                        running.Exited += (_, _) => exited.Set();
                        if (!running.HasExited) exited.Wait();
                    }
                    catch (Exception)
                    {
                        while (FindRunning(name, full) is { } alive)
                        {
                            alive.Dispose();
                            gate.Wait(2000);
                        }
                    }
                }

                clock.Restart();
                limit = TimeSpan.FromSeconds(10);
                gate.Wait(2000);
            }

            Engine.DeactivateNow();
        }
        catch (Exception ex)
        {
            LogService.Error($"--launch: {ex.Message}");
            try { Engine.DeactivateNow(); } catch { }
        }
    }

    private static System.Diagnostics.Process? FindRunning(string name, string full)
    {
        System.Diagnostics.Process? match = null;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(name))
        {
            if (match != null) { p.Dispose(); continue; }
            bool same;
            try { same = string.Equals(p.MainModule?.FileName, full, StringComparison.OrdinalIgnoreCase); }
            catch { same = true; }
            if (same) match = p; else p.Dispose();
        }

        return match;
    }
}
