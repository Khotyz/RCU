using RedControlUtility.Models;
using static RedControlUtility.UiHelper;

namespace RedControlUtility.Services;

public static class ProfileSummary
{
    public static List<OverlayItem> Build(AppProfile p, GraphicsCapabilities c, bool fsrAvailable)
    {
        var src = p.UseGlobal && App.CurrentProfile.GlobalGame is { } shared ? shared : p;
        var g = src.Graphics;
        var items = new List<OverlayItem>();
        string OnOff(bool v) => v ? L("Common.On") : L("Common.Off");
        void Flag(string name, bool? v) { if (v != null) items.Add(new OverlayItem(name, OnOff(v.Value), v.Value)); }
        void Val(string name, bool? on, string value)
        {
            if (on == null) return;
            items.Add(new OverlayItem(name, on.Value ? value : L("Common.Off"), on.Value));
        }

        if (c.AntiLag) Flag("Anti-Lag", g.AntiLag);
        if (c.Afmf) Flag("AFMF", g.Afmf);
        if (fsrAvailable && g.Fsr != null)
        {
            string label = FsrCompatService.Label();
            if (g.Fsr == true)
            {
                var info = FsrCompatService.Evaluate(p);
                items.Add(new OverlayItem(label, info.Short, info.Ok));
            }
            else items.Add(new OverlayItem(label, OnOff(false), false));
        }
        if (c.FsrFg) Flag("FSR Frame Generation", g.FsrFg);
        if (c.Rsr) Val("RSR", g.Rsr, g.RsrSharpness != null ? $"{g.RsrSharpness}%" : L("Common.On"));
        if (c.ImageSharpening) Val("Image Sharpening", g.ImageSharpening, g.ImageSharpeningLevel != null ? $"{g.ImageSharpeningLevel}%" : L("Common.On"));
        if (c.Boost) Flag("Radeon Boost", g.Boost);
        if (c.EnhancedSync) Flag("Enhanced Sync", g.EnhancedSync);
        if (c.VSync && g.VSyncMode != null) items.Add(new OverlayItem("V-Sync", g.VSyncMode.ToString() ?? "", true));
        if (c.Chill) Val("Radeon Chill", g.Chill, g.ChillMinFps != null && g.ChillMaxFps != null ? $"{g.ChillMinFps}-{g.ChillMaxFps} fps" : L("Common.On"));
        if (c.Frtc) Val("FRTC", g.Frtc, g.FrtcFps != null ? $"{g.FrtcFps} fps" : L("Common.On"));
        if (src.PowerLimitPercent != null) items.Add(new OverlayItem(L("Notify.Power"), $"{src.PowerLimitPercent:+0;-0;0}%", true));
        var d = src.Display;
        if (d != null)
        {
            if (d.Temperature != null) items.Add(new OverlayItem(L("Notify.ColorTemp"), $"{d.Temperature} K", true));
            Flag("GPU Scaling", d.GpuScaling);
            Flag("VSR", d.Vsr);
            if (d.RefreshRate != null) items.Add(new OverlayItem(L("Notify.RefreshRate"), $"{d.RefreshRate} Hz", true));
        }

        if (items.Count == 0) items.Add(new OverlayItem(L("Notify.NoChanges"), string.Empty, false));
        return items;
    }
}
