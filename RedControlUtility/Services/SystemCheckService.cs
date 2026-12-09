using RedControlUtility.Models;
using RedControlUtility.Services.Adl;

namespace RedControlUtility.Services;

public enum SystemCheckState
{
    Active,
    Inactive
}

public sealed record SystemCheckRow(string Name, string Status, SystemCheckState State, string Tip, string Note = "");

public static class SystemCheckService
{
    private static string OnOff(bool on) => UiHelper.L(on ? "Common.On" : "Common.Off");

    public static List<SystemCheckRow> Read()
    {
        var rows = new List<SystemCheckRow>();

        var hags = GraphicsSystemService.Read(SystemSettingKind.Hags);
        if (hags.Available)
        {
            string text = !hags.Configured ? UiHelper.L("System.StateDefault") : OnOff(hags.On);
            if (hags.RebootPending) text += $" ({UiHelper.L("System.RebootPending")})";
            bool warn = App.Hardware.CurrentGpu.Architecture == GpuArchitecture.Rdna2 && !(hags.Configured && !hags.On);
            rows.Add(new SystemCheckRow(UiHelper.L("System.Hags"), text, hags.On ? SystemCheckState.Active : SystemCheckState.Inactive, UiHelper.L("System.HagsTip"),
                warn ? UiHelper.L("Check.HagsRdna2") : string.Empty));
        }

        var mpo = GraphicsSystemService.Read(SystemSettingKind.Mpo);
        if (mpo.Available)
        {
            string text = OnOff(!mpo.On);
            if (mpo.RebootPending) text += $" ({UiHelper.L("System.RebootPending")})";
            rows.Add(new SystemCheckRow(UiHelper.L("Check.Mpo"), text, mpo.On ? SystemCheckState.Inactive : SystemCheckState.Active, UiHelper.L("Check.MpoTip")));
        }

        var caps = App.Hardware.Caps;
        if (caps.SamSupported)
            rows.Add(new SystemCheckRow(UiHelper.L("Info.Sam"), OnOff(caps.SamEnabled), caps.SamEnabled ? SystemCheckState.Active : SystemCheckState.Inactive, UiHelper.L("InfoTip.Sam")));

        return rows;
    }

    public static List<SystemCheckRow> ReadAdaptiveSync()
    {
        var rows = new List<SystemCheckRow>();
        try
        {
            var displays = App.Hardware.ReadDisplays(true, true);
            var fs = DriverFsrService.ReadFreeSync(App.Hardware.CurrentGpu.Index, true);
            for (int i = 0; i < displays.Count; i++)
            {
                var d = displays[i];
                int j = fs.Count == displays.Count ? i : (displays.Count == 1 && fs.Count > 0 ? 0 : -1);
                bool supported = j >= 0 ? fs[j].Supported : d.Caps.FreeSync;
                bool on = supported && (j >= 0 ? fs[j].Enabled : d.Current.FreeSync == true);
                double min = j >= 0 && fs[j].MaxHz > 0 ? fs[j].MinHz : d.Caps.FreeSyncMinHz;
                double max = j >= 0 && fs[j].MaxHz > 0 ? fs[j].MaxHz : d.Caps.FreeSyncMaxHz;

                string name = displays.Count > 1 ? $"{UiHelper.L("Display.FreeSync")} ({d.Name})" : UiHelper.L("Display.FreeSync");
                string note = on && max > 0 ? UiHelper.L("Display.FreeSyncRange", (int)Math.Round(min), (int)Math.Round(max)) : string.Empty;
                rows.Add(new SystemCheckRow(name, OnOff(on), on ? SystemCheckState.Active : SystemCheckState.Inactive, UiHelper.L("Display.FreeSyncTip"), note));
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"FreeSync check: {ex.Message}");
        }

        return rows;
    }
}
