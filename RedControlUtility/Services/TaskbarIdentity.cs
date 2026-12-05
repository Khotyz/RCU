using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RedControlUtility.Services;

public static class TaskbarIdentity
{
    public const string AppId = "Khotyz.RedControlUtility";

    private static readonly Guid AppModelFormat = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Pointer;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        int GetCount(out uint count);
        int GetAt(uint index, out PropertyKey key);
        int GetValue(ref PropertyKey key, out PropVariant value);
        int SetValue(ref PropertyKey key, ref PropVariant value);
        int Commit();
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    private static extern int InitPropVariantFromString(string value, out PropVariant variant);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant variant);

    public static void SetProcessId()
    {
        try
        {
            SetCurrentProcessExplicitAppUserModelID(AppId);
        }
        catch (Exception ex)
        {
            LogService.Warn($"AppUserModelID: {ex.Message}");
        }
    }

    public static void Apply(IntPtr hwnd, Windows.UI.Color accent)
    {
        try
        {
            string icoPath = WriteIcon(accent);
            if (icoPath.Length == 0) return;

            Guid iid = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out IPropertyStore store) != 0 || store == null) return;
            try
            {
                string exe = Environment.ProcessPath ?? "";
                Set(store, 5, AppId);
                Set(store, 2, $"\"{exe}\"");
                Set(store, 3, $"{icoPath},0");
                Set(store, 4, "Red Control Utility");
                store.Commit();
                LogService.Info($"Taskbar identity applied: {AppId}, icon {System.IO.Path.GetFileName(icoPath)}");
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"Taskbar identity: {ex.Message}");
        }
    }

    private static void Set(IPropertyStore store, uint id, string value)
    {
        PropertyKey key = new() { FormatId = AppModelFormat, PropertyId = id };
        if (InitPropVariantFromString(value, out PropVariant pv) != 0) return;
        try
        {
            store.SetValue(ref key, ref pv);
        }
        finally
        {
            PropVariantClear(ref pv);
        }
    }

    private static string WriteIcon(Windows.UI.Color accent)
    {
        try
        {
            string dir = System.IO.Path.Combine(AppPaths.LocalDir, "icons");
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, $"taskbar-{accent.R:X2}{accent.G:X2}{accent.B:X2}.ico");
            if (System.IO.File.Exists(path)) return path;

            foreach (string old in System.IO.Directory.GetFiles(dir, "taskbar-*.ico"))
            {
                try { System.IO.File.Delete(old); } catch { }
            }

            int[] sizes = { 16, 24, 32, 48, 64, 256 };
            var images = new List<byte[]>();
            foreach (int s in sizes)
            {
                using Bitmap bmp = LogoRenderer.Render(s, Color.FromArgb(accent.R, accent.G, accent.B), LogoStyle.Tuned);
                using var ms = new System.IO.MemoryStream();
                bmp.Save(ms, ImageFormat.Png);
                images.Add(ms.ToArray());
            }

            using var fs = System.IO.File.Create(path);
            using var w = new System.IO.BinaryWriter(fs);
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dim = sizes[i] >= 256 ? (byte)0 : (byte)sizes[i];
                w.Write(dim);
                w.Write(dim);
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write(images[i].Length);
                w.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] img in images) w.Write(img);
            return path;
        }
        catch (Exception ex)
        {
            LogService.Warn($"Taskbar icon file: {ex.Message}");
            return "";
        }
    }
}
