using RedControlUtility.Models;

namespace RedControlUtility.Services;

public enum SystemCheckState
{
    Active,
    Inactive
}

public sealed record SystemCheckRow(string Name, string Status, SystemCheckState State, string Tip, string Note = "");

public static class SystemCheckService
{
    public static List<SystemCheckRow> Read()
    {
        var rows = new List<SystemCheckRow>();

        var hags = GraphicsSystemService.Read(SystemSettingKind.Hags);
        if (hags.Available)
        {
            string text = !hags.Configured ? UiHelper.L("Check.Default") : hags.On ? UiHelper.L("Check.Active") : UiHelper.L("Check.Inactive");
            if (hags.RebootPending) text += $" ({UiHelper.L("System.RebootPending")})";
            bool warn = App.Hardware.CurrentGpu.Architecture == GpuArchitecture.Rdna2 && !(hags.Configured && !hags.On);
            rows.Add(new SystemCheckRow(UiHelper.L("Check.Hags"), text, hags.On ? SystemCheckState.Active : SystemCheckState.Inactive, UiHelper.L("Check.HagsTip"),
                warn ? UiHelper.L("Check.HagsRdna2") : string.Empty));
        }

        var mpo = GraphicsSystemService.Read(SystemSettingKind.Mpo);
        if (mpo.Available)
        {
            string text = mpo.On ? UiHelper.L("Check.Inactive") : UiHelper.L("Check.Active");
            if (mpo.RebootPending) text += $" ({UiHelper.L("System.RebootPending")})";
            rows.Add(new SystemCheckRow(UiHelper.L("Check.Mpo"), text, mpo.On ? SystemCheckState.Inactive : SystemCheckState.Active, UiHelper.L("Check.MpoTip")));
        }

        var caps = App.Hardware.Caps;
        if (caps.SamSupported)
            rows.Add(new SystemCheckRow(UiHelper.L("Check.Bar"), caps.SamEnabled ? UiHelper.L("Check.Active") : UiHelper.L("Check.InactiveBios"),
                caps.SamEnabled ? SystemCheckState.Active : SystemCheckState.Inactive, UiHelper.L("Check.BarTip")));

        return rows;
    }
}
