namespace RedControlUtility.Linux.App.Services;

public static class Demo
{
    private static Timer? _timer;
    private static string _hwmon = string.Empty;
    private static string _device = string.Empty;
    private static int _tick;

    public static void Start()
    {
        string root = Path.Combine(Path.GetTempPath(), "rcu-demo", "drm");
        _device = Path.Combine(root, "card0", "device");
        _hwmon = Path.Combine(_device, "hwmon", "hwmon0");
        Directory.CreateDirectory(_hwmon);
        Environment.SetEnvironmentVariable("RCU_DRM_ROOT", root);
        Environment.SetEnvironmentVariable("RCU_DEMO", "1");
        Put(_device, "vendor", "0x1002");
        Put(_device, "device", "0x73df");
        Put(_device, "revision", "0xc0");
        Put(_device, "mem_info_vram_total", "12868124672");
        Put(_device, "power_dpm_force_performance_level", "auto");
        Put(_device, "pp_od_clk_voltage", "OD_SCLK:\n0: 500Mhz\n1: 2650Mhz\nOD_MCLK:\n1: 1250Mhz\nOD_VDDGFX_OFFSET:\n0mV\nOD_RANGE:\nSCLK: 500Mhz 2800Mhz\nMCLK: 674Mhz 1075Mhz\nVDDGFX_OFFSET: -200mV 0mV\n");
        Put(_hwmon, "name", "amdgpu");
        Put(_hwmon, "temp1_label", "edge");
        Put(_hwmon, "temp2_label", "junction");
        Put(_hwmon, "temp3_label", "mem");
        Put(_hwmon, "power1_cap", "203000000");
        Put(_hwmon, "power1_cap_default", "190000000");
        Put(_hwmon, "power1_cap_max", "250000000");
        Put(_hwmon, "power1_cap_min", "100000000");
        Put(_hwmon, "pwm1_enable", "2");
        Update();
        _timer = new Timer(_ => Update(), null, 1000, 1000);
    }

    private static void Put(string dir, string name, string value)
    {
        try { File.WriteAllText(Path.Combine(dir, name), value); }
        catch (Exception) { }
    }

    private static void Update()
    {
        _tick++;
        double w = Math.Sin(_tick / 6.0);
        int usage = (int)(60 + 30 * w);
        Put(_device, "gpu_busy_percent", usage.ToString());
        Put(_device, "mem_info_vram_used", (6_500_000_000L + (long)(w * 300_000_000)).ToString());
        Put(_hwmon, "temp1_input", ((int)(62000 + 5000 * w)).ToString());
        Put(_hwmon, "temp2_input", ((int)(76000 + 6000 * w)).ToString());
        Put(_hwmon, "temp3_input", ((int)(70000 + 3000 * w)).ToString());
        Put(_hwmon, "power1_average", ((long)(150_000_000 + 40_000_000 * w)).ToString());
        Put(_hwmon, "fan1_input", ((int)(1400 + 200 * w)).ToString());
        Put(_hwmon, "pwm1", ((int)(100 + 20 * w)).ToString());
        Put(_hwmon, "in0_input", ((int)(1050 + 40 * w)).ToString());
        Put(_hwmon, "freq1_input", ((long)((2300 + 120 * w) * 1_000_000)).ToString());
        Put(_hwmon, "freq2_input", "2250000000");
    }
}
