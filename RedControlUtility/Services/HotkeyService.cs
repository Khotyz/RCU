using System.Runtime.InteropServices;

namespace RedControlUtility.Services;

public sealed class HotkeyService : IDisposable
{
    private const int HotkeyBase = 0x5243;
    public const int SlotProfile = 0, SlotMetrics = 1, SlotNextProfile = 2;
    private const int Slots = 3;
    private const uint WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public const uint ModAlt = MOD_ALT, ModCtrl = MOD_CONTROL, ModShift = MOD_SHIFT;

    public static readonly (string Group, uint Mods, uint Key)[] Suggestions =
    {
        ("ref", MOD_CONTROL | MOD_SHIFT, 0x4F),
        ("ref", MOD_ALT, 0x52),
        ("ref", MOD_ALT, 0x5A),
        ("", MOD_ALT, 0x31),
        ("", MOD_ALT, 0x32),
        ("", MOD_ALT, 0x33),
        ("", MOD_CONTROL | MOD_ALT, 0x4F),
        ("", MOD_CONTROL | MOD_ALT, 0x47),
        ("", MOD_CONTROL | MOD_ALT, 0x4D),
        ("", MOD_CONTROL | MOD_ALT, 0x79),
        ("", MOD_CONTROL | MOD_ALT, 0x7A),
    };

    private static readonly Dictionary<uint, string> NamedKeys = new()
    {
        [0x21] = "PgUp", [0x22] = "PgDn", [0x23] = "End", [0x24] = "Home", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
        [0x2C] = "PrtScn", [0x2D] = "Insert", [0x13] = "Pause", [0x91] = "ScrollLock", [0xC0] = "`", [0xBD] = "-", [0xBB] = "=",
        [0xDB] = "[", [0xDD] = "]", [0xBA] = ";", [0xDE] = "'", [0xBC] = ",", [0xBE] = ".", [0xBF] = "/", [0xDC] = "\\",
    };

    public static string KeyName(uint vk)
    {
        if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
        if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
        return NamedKeys.TryGetValue(vk, out var n) ? n : $"Key {vk:X2}";
    }

    public static string Format(uint mods, uint vk)
    {
        var parts = new List<string>();
        if ((mods & MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((mods & MOD_ALT) != 0) parts.Add("Alt");
        if ((mods & MOD_SHIFT) != 0) parts.Add("Shift");
        parts.Add(KeyName(vk));
        return string.Join("+", parts);
    }

    public static bool IsAllowedKey(uint vk) => vk is not (0x1B or 0x0D or 0x09 or 0x20 or 0x08 or 0x2E) && (vk is >= 0x21 and <= 0x28 or >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0x60 and <= 0x69 or >= 0x70 and <= 0x87 || NamedKeys.ContainsKey(vk));

    public static HotkeyService Shared { get; } = new();

    private readonly SubclassProc _proc;
    private IntPtr _hwnd;
    private readonly bool[] _registered = new bool[Slots];

    public event Action<int>? Pressed;

    private HotkeyService()
    {
        _proc = WndProc;
    }

    public void Initialize(IntPtr hwnd)
    {
        if (_hwnd != IntPtr.Zero) return;
        _hwnd = hwnd;
        SetWindowSubclass(hwnd, _proc, (UIntPtr)2, UIntPtr.Zero);
    }

    public bool Apply(int slot, bool enabled, uint mods, uint key)
    {
        if (_hwnd == IntPtr.Zero || slot < 0 || slot >= Slots) return false;
        if (_registered[slot])
        {
            UnregisterHotKey(_hwnd, HotkeyBase + slot);
            _registered[slot] = false;
        }

        if (!enabled) return true;
        _registered[slot] = RegisterHotKey(_hwnd, HotkeyBase + slot, mods | MOD_NOREPEAT, key);
        if (!_registered[slot]) LogService.Error($"Hotkey {Format(mods, key)} could not be registered (error {Marshal.GetLastWin32Error()})");
        return _registered[slot];
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (msg == WM_HOTKEY && (int)wParam >= HotkeyBase && (int)wParam < HotkeyBase + Slots)
        {
            try { Pressed?.Invoke((int)wParam - HotkeyBase); }
            catch (Exception ex) { LogService.Error($"Hotkey: {ex.Message}"); }
            return IntPtr.Zero;
        }

        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hwnd == IntPtr.Zero) return;
        for (int i = 0; i < Slots; i++)
        {
            if (_registered[i]) UnregisterHotKey(_hwnd, HotkeyBase + i);
            _registered[i] = false;
        }

        RemoveWindowSubclass(_hwnd, _proc, (UIntPtr)2);
        _hwnd = IntPtr.Zero;
    }
}
