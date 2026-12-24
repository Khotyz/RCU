using RedControlUtility.Models;

namespace RedControlUtility.Services.Adlx;

public sealed partial class AdlxSession
{
    private static class ExtraSlot
    {
        public const int SystemMultimedia = 4, SystemVgm = 6;
        public const int MediaUpscale = 4, MediaSuperResolution = 5;
        public const int TuningSupportedPreset = 7, TuningGetPreset = 13;
        public const int PresetSupported = 3, PresetCurrent = 8, PresetSet = 13;
        public const int FeatureSupported = 3, FeatureEnabled = 4, FeatureSetEnabled = 5;
        public const int UpscaleRange = 5, UpscaleSharpness = 6, UpscaleSet = 7, UpscaleSetSharpness = 8;
        public const int VgmSupported = 3, VgmGetOption = 5, VgmGetOptions = 6, VgmSetOption = 7;
        public const int OptionName = 3, OptionCarved = 5;
    }

    private bool ExtraBlocked(string name)
    {
        lock (_faulted) return _faulted.Contains($"ext:{name}:0");
    }

    private void ExtraMark(string name, bool entering)
    {
        string key = $"ext:{name}:0";
        string[] snapshot;
        lock (_faulted)
        {
            if (entering) _faulted.Add(key);
            else _faulted.Remove(key);
            snapshot = _faulted.ToArray();
        }

        if (_faultKey.Length > 0) FaultStore.Save(_faultKey, snapshot);
    }

    private T ExtraGuard<T>(string name, T fallback, Func<T> body)
    {
        if (ExtraBlocked(name)) return fallback;
        ExtraMark(name, true);
        try
        {
            T result = body();
            ExtraMark(name, false);
            return result;
        }
        catch (Exception ex)
        {
            LogService.Warn($"ADLX extra {name}: {ex.GetType().Name}");
            return fallback;
        }
    }

    private AdlxObject? SystemInterface(string name, int slot)
    {
        if (_system == null) return null;
        using var iface = _system.Query(name);
        if (iface == null) return null;
        return iface.GetPtr(slot, out IntPtr p).Succeeded() && p != IntPtr.Zero ? new AdlxObject(p) : null;
    }

    private AdlxObject? MediaFeature(int slot)
    {
        if (_gpu == null) return null;
        using var media = SystemInterface("IADLXSystem2", ExtraSlot.SystemMultimedia);
        if (media == null) return null;
        return media.GetPtrWith(slot, _gpu.Ptr, out IntPtr p).Succeeded() && p != IntPtr.Zero ? new AdlxObject(p) : null;
    }

    private AdlxObject? PresetTuning()
    {
        if (_tuning == null || _gpu == null) return null;
        if (!_tuning.GetBoolWith(ExtraSlot.TuningSupportedPreset, _gpu.Ptr, out bool supported).Succeeded() || !supported) return null;
        if (!_tuning.GetPtrWith(ExtraSlot.TuningGetPreset, _gpu.Ptr, out IntPtr p).Succeeded() || p == IntPtr.Zero) return null;
        var raw = new AdlxObject(p);
        var typed = raw.Query("IADLXGPUPresetTuning");
        if (typed == null) return raw;
        raw.Dispose();
        return typed;
    }

    private AdlxObject? VgmFeature() => SystemInterface("IADLXSystem3", ExtraSlot.SystemVgm);

    public AdlxExtras ReadExtras()
    {
        var e = new AdlxExtras();
        lock (_sync)
        {
            if (_system == null || _gpu == null) return e;
            ExtraGuard("video", false, () =>
            {
                using (var f = MediaFeature(ExtraSlot.MediaSuperResolution))
                {
                    if (f != null && f.Supported(ExtraSlot.FeatureSupported))
                    {
                        e.VideoSuperResolution = true;
                        if (f.GetBool(ExtraSlot.FeatureEnabled, out bool on).Succeeded()) e.VideoSuperResolutionOn = on;
                    }
                }

                using (var f = MediaFeature(ExtraSlot.MediaUpscale))
                {
                    if (f != null && f.Supported(ExtraSlot.FeatureSupported))
                    {
                        e.VideoUpscale = true;
                        if (f.GetBool(ExtraSlot.FeatureEnabled, out bool on).Succeeded()) e.VideoUpscaleOn = on;
                        if (f.GetRange(ExtraSlot.UpscaleRange, out var range).Succeeded() && range.IsValid)
                        {
                            e.SharpnessMin = range.Min;
                            e.SharpnessMax = range.Max;
                            if (f.GetInt(ExtraSlot.UpscaleSharpness, out int sharp).Succeeded()) e.Sharpness = range.Clamp(sharp);
                        }
                        else
                        {
                            e.VideoUpscale = false;
                        }
                    }
                }

                return true;
            });

            ExtraGuard("preset", false, () =>
            {
                using var p = PresetTuning();
                if (p == null) return false;
                for (int i = 0; i < AdlxExtras.PresetIds.Length; i++)
                {
                    if (!p.Supported(ExtraSlot.PresetSupported + i)) continue;
                    e.Presets.Add(AdlxExtras.PresetIds[i]);
                    if (p.GetBool(ExtraSlot.PresetCurrent + i, out bool current).Succeeded() && current) e.CurrentPreset = AdlxExtras.PresetIds[i];
                }

                return true;
            });

            ExtraGuard("sam", false, () =>
            {
                using var f = GetSam();
                if (f == null || !f.Supported(ExtraSlot.FeatureSupported)) return false;
                e.Sam = true;
                if (f.GetBool(ExtraSlot.FeatureEnabled, out bool on).Succeeded()) e.SamOn = on;
                return true;
            });

            ExtraGuard("vgm", false, () =>
            {
                using var v = VgmFeature();
                if (v == null || !v.Supported(ExtraSlot.VgmSupported)) return false;
                using var list = v.GetPtr(ExtraSlot.VgmGetOptions, out IntPtr lp).Succeeded() && lp != IntPtr.Zero ? new AdlxObject(lp) : null;
                if (list == null) return false;
                var items = list.ListItems();
                try
                {
                    string current = string.Empty;
                    using (var cur = v.GetPtr(ExtraSlot.VgmGetOption, out IntPtr cp).Succeeded() && cp != IntPtr.Zero ? new AdlxObject(cp) : null)
                    {
                        if (cur != null && cur.GetString(ExtraSlot.OptionName, out string cn).Succeeded()) current = cn;
                    }

                    foreach (var item in items)
                    {
                        string name = item.GetString(ExtraSlot.OptionName, out string n).Succeeded() ? n : string.Empty;
                        if (item.GetDouble(ExtraSlot.OptionCarved, out double gb).Succeeded() && gb > 0) name = $"{name} ({gb:0.#} GB)".Trim();
                        e.VgmOptions.Add(name);
                        if (current.Length > 0 && name.StartsWith(current, StringComparison.Ordinal)) e.VgmCurrent = e.VgmOptions.Count - 1;
                    }
                }
                finally
                {
                    foreach (var item in items) item.Dispose();
                }

                e.Vgm = e.VgmOptions.Count > 1;
                return e.Vgm;
            });
        }

        return e;
    }

    public AdlxResult SetVideoSuperResolution(bool on)
    {
        lock (_sync)
        {
            using var f = MediaFeature(ExtraSlot.MediaSuperResolution);
            return f == null ? AdlxResult.NotSupported : f.SetBool(ExtraSlot.FeatureSetEnabled, on);
        }
    }

    public AdlxResult SetVideoUpscale(bool on, int sharpness)
    {
        lock (_sync)
        {
            using var f = MediaFeature(ExtraSlot.MediaUpscale);
            if (f == null) return AdlxResult.NotSupported;
            var r = f.SetBool(ExtraSlot.UpscaleSet, on);
            if (!r.Succeeded()) return r;
            return on ? f.SetInt(ExtraSlot.UpscaleSetSharpness, sharpness) : r;
        }
    }

    public AdlxResult SetPreset(string id)
    {
        int index = Array.IndexOf(AdlxExtras.PresetIds, id);
        if (index < 0) return AdlxResult.InvalidArgs;
        lock (_sync)
        {
            using var p = PresetTuning();
            return p == null ? AdlxResult.NotSupported : p.Invoke(ExtraSlot.PresetSet + index);
        }
    }

    public AdlxResult SetVgm(int index)
    {
        lock (_sync)
        {
            using var v = VgmFeature();
            if (v == null) return AdlxResult.NotSupported;
            using var list = v.GetPtr(ExtraSlot.VgmGetOptions, out IntPtr lp).Succeeded() && lp != IntPtr.Zero ? new AdlxObject(lp) : null;
            if (list == null) return AdlxResult.NotSupported;
            var items = list.ListItems();
            try
            {
                return index < 0 || index >= items.Count ? AdlxResult.InvalidArgs : v.SetPtr(ExtraSlot.VgmSetOption, items[index].Ptr);
            }
            finally
            {
                foreach (var item in items) item.Dispose();
            }
        }
    }
}
