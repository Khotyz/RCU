using System.Runtime.InteropServices;
using Microsoft.Win32;
using RedControlUtility.Models;

namespace RedControlUtility.Services;

public sealed class PowerSourceService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLine;
        public byte BatteryFlag;
        public byte BatteryPercent;
        public byte SystemFlag;
        public int LifeTime;
        public int FullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    private readonly object _gate = new();
    private readonly SemaphoreSlim _busy = new(1, 1);
    private Timer? _timer;
    private bool _hooked;
    private bool _engineHooked;
    private bool? _onBattery;
    private string? _previousName;

    public event Action<bool>? Changed;

    public static bool? ReadOnBattery()
    {
        try
        {
            if (!GetSystemPowerStatus(out var s)) return null;
            return s.AcLine switch { 0 => true, 1 => false, _ => null };
        }
        catch
        {
            return null;
        }
    }

    public static bool HasBattery
    {
        get
        {
            try
            {
                return GetSystemPowerStatus(out var s) && s.BatteryFlag != 128 && s.BatteryFlag != 255;
            }
            catch
            {
                return false;
            }
        }
    }

    public void Apply()
    {
        bool enabled = App.Settings.Current.BatteryProfileEnabled && !App.SafeMode && HasBattery;
        lock (_gate)
        {
            if (enabled && _timer == null)
            {
                _onBattery = ReadOnBattery();
                _timer = new Timer(_ => Check(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
                try
                {
                    SystemEvents.PowerModeChanged += OnPowerModeChanged;
                    _hooked = true;
                }
                catch (Exception ex)
                {
                    LogService.Warn($"Power mode events unavailable, polling only: {ex.Message}");
                }

                if (!_engineHooked)
                {
                    App.Engine.ActiveChanged += OnGameChanged;
                    _engineHooked = true;
                }
            }
            else if (!enabled && _timer != null)
            {
                _timer.Dispose();
                _timer = null;
                if (_hooked)
                {
                    SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                    _hooked = false;
                }

                _previousName = null;
            }
        }

        if (enabled) _ = Reconcile();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.StatusChange || e.Mode == PowerModes.Resume) Check();
    }

    private void OnGameChanged(AppProfile? active)
    {
        try
        {
            if (active == null) _ = Reconcile();
        }
        catch (Exception ex)
        {
            LogService.Error($"Power source game change: {ex.Message}");
        }
    }

    private void Check()
    {
        try
        {
            var now = ReadOnBattery();
            if (now == null) return;
            lock (_gate)
            {
                if (_onBattery == now) return;
                _onBattery = now;
            }

            Changed?.Invoke(now.Value);
            _ = Reconcile();
        }
        catch (Exception ex)
        {
            LogService.Error($"Power source check: {ex.Message}");
        }
    }

    private async Task Reconcile()
    {
        if (!await _busy.WaitAsync(0)) return;
        try
        {
            var s = App.Settings.Current;
            bool? battery;
            lock (_gate) battery = _onBattery;
            if (!s.BatteryProfileEnabled || battery == null || App.ArchMismatchPending) return;
            if (App.Engine.Active != null) return;

            if (battery == true)
            {
                if (_previousName != null || string.IsNullOrWhiteSpace(s.BatteryProfileName)) return;
                var target = Find(s.BatteryProfileName);
                if (target == null || target.Active || !SameArchitecture(target)) return;
                string before = App.CurrentProfile.ProfileName;
                await App.SwitchProfileAsync(target.Id);
                _previousName = before;
                AppliesLogService.Record("power source", "battery", $"switched to {target.Profile.ProfileName}");
            }
            else
            {
                if (_previousName == null) return;
                string wanted = _previousName;
                _previousName = null;
                var target = Find(wanted);
                if (target == null || target.Active || !SameArchitecture(target)) return;
                await App.SwitchProfileAsync(target.Id);
                AppliesLogService.Record("power source", "ac", $"switched to {target.Profile.ProfileName}");
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Power source switch: {ex.Message}");
        }
        finally
        {
            _busy.Release();
        }
    }

    private static ProfileEntry? Find(string name) =>
        App.Library.List().FirstOrDefault(e => string.Equals(e.Profile.ProfileName, name, StringComparison.CurrentCultureIgnoreCase));

    private static bool SameArchitecture(ProfileEntry e)
    {
        var now = App.Hardware.CurrentGpu.Architecture;
        var arch = e.Profile.Architecture;
        return arch == GpuArchitecture.Unknown || now == GpuArchitecture.Unknown || arch == now;
    }
}
