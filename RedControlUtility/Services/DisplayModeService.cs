using System.Runtime.InteropServices;

namespace RedControlUtility.Services;

public static class DisplayModeService
{
    private const int EnumCurrentSettings = -1;
    private const uint DmDisplayFrequency = 0x400000;
    private const uint CdsFullscreen = 0x4;
    private const int DispChangeSuccessful = 0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields;
        public int PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TtOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency, IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? device, int mode, ref DevMode dm);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsExW(string? device, ref DevMode dm, IntPtr hwnd, uint flags, IntPtr param);

    private static DevMode Fresh() => new() { Size = (short)Marshal.SizeOf<DevMode>() };

    public static int CurrentRefresh()
    {
        try
        {
            var dm = Fresh();
            return EnumDisplaySettingsW(null, EnumCurrentSettings, ref dm) ? dm.DisplayFrequency : 0;
        }
        catch
        {
            return 0;
        }
    }

    public static List<int> AvailableRefreshRates()
    {
        var rates = new SortedSet<int>();
        try
        {
            var cur = Fresh();
            if (!EnumDisplaySettingsW(null, EnumCurrentSettings, ref cur)) return new List<int>();
            for (int i = 0; i < 512; i++)
            {
                var dm = Fresh();
                if (!EnumDisplaySettingsW(null, i, ref dm)) break;
                if (dm.PelsWidth == cur.PelsWidth && dm.PelsHeight == cur.PelsHeight && dm.BitsPerPel == cur.BitsPerPel && dm.DisplayFrequency > 1)
                    rates.Add(dm.DisplayFrequency);
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Refresh rates: {ex.Message}");
        }

        return rates.ToList();
    }

    public static bool SetRefresh(int hz)
    {
        try
        {
            var dm = Fresh();
            if (!EnumDisplaySettingsW(null, EnumCurrentSettings, ref dm)) return false;
            if (dm.DisplayFrequency == hz) return true;
            dm.DisplayFrequency = hz;
            dm.Fields = (int)DmDisplayFrequency;
            int r = ChangeDisplaySettingsExW(null, ref dm, IntPtr.Zero, CdsFullscreen, IntPtr.Zero);
            LogService.Info($"Refresh rate set to {hz} Hz: result {r}");
            return r == DispChangeSuccessful;
        }
        catch (Exception ex)
        {
            LogService.Error($"Refresh rate: {ex.Message}");
            return false;
        }
    }
}
