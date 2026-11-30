namespace RedControlUtility.Services;

public static class EngineDetector
{
    private static readonly Dictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string Detect(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return string.Empty;
        lock (Cache)
        {
            if (Cache.TryGetValue(exePath, out var cached)) return cached;
        }

        string result = string.Empty;
        try
        {
            string engine = DetectEngine(exePath);
            string api = DetectApi(exePath);
            result = engine.Length > 0 && api.Length > 0 ? $"{engine} · {api}" : engine.Length > 0 ? engine : api;
        }
        catch
        {
        }

        lock (Cache) Cache[exePath] = result;
        return result;
    }

    private static bool Has(string? dir, string name) => dir != null && (File.Exists(Path.Combine(dir, name)) || Directory.Exists(Path.Combine(dir, name)));

    private static string DetectEngine(string exePath)
    {
        string? dir = Path.GetDirectoryName(exePath);
        string? parent = dir == null ? null : Path.GetDirectoryName(dir);
        string? grand = parent == null ? null : Path.GetDirectoryName(parent);
        string stem = Path.GetFileNameWithoutExtension(exePath);

        if (Has(dir, "UnityPlayer.dll") || Has(dir, stem + "_Data")) return "Unity";
        if (grand != null && (Has(grand, Path.Combine("Content", "Paks")) || (Has(grand, "Engine") && Has(grand, "Content")))) return "Unreal Engine";
        if (Has(dir, "UE4Game.exe") || Has(parent, Path.Combine("Content", "Paks"))) return "Unreal Engine";
        if (stem.Contains("godot", StringComparison.OrdinalIgnoreCase) || Has(dir, stem + ".pck")) return "Godot";
        if (Has(dir, "CrySystem.dll") || Has(parent, Path.Combine("Bin64", "CrySystem.dll"))) return "CryEngine";
        if (Has(dir, "tier0.dll") || Has(parent, Path.Combine("bin", "tier0.dll")) || Has(dir, Path.Combine("bin", "tier0.dll"))) return "Source";
        if (Has(dir, "data.win")) return "GameMaker";
        return string.Empty;
    }

    private static string DetectApi(string exePath)
    {
        var imports = ReadImports(exePath);
        var found = new List<string>();
        bool Any(params string[] names) => names.Any(n => imports.Contains(n));
        if (Any("vulkan-1.dll")) found.Add("Vulkan");
        if (Any("d3d12.dll")) found.Add("DX12");
        if (Any("d3d11.dll")) found.Add("DX11");
        if (Any("d3d9.dll", "d3d10.dll", "d3d10_1.dll")) found.Add("DX9");
        if (Any("opengl32.dll")) found.Add("OpenGL");
        return string.Join("/", found);
    }

    private static HashSet<string> ReadImports(string path)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var br = new BinaryReader(fs);
        if (fs.Length < 0x100) return names;
        fs.Position = 0x3C;
        int pe = br.ReadInt32();
        if (pe <= 0 || pe > fs.Length - 256) return names;
        fs.Position = pe;
        if (br.ReadUInt32() != 0x4550) return names;
        fs.Position = pe + 6;
        ushort sectionCount = br.ReadUInt16();
        fs.Position = pe + 20;
        ushort optSize = br.ReadUInt16();
        long opt = pe + 24;
        fs.Position = opt;
        ushort magic = br.ReadUInt16();
        long dir = opt + (magic == 0x20B ? 112 : 96);
        fs.Position = dir + 8;
        uint importRva = br.ReadUInt32();
        if (importRva == 0 || sectionCount == 0 || sectionCount > 96) return names;

        long sectionTable = opt + optSize;
        var sections = new (uint Va, uint Size, uint Raw)[sectionCount];
        for (int i = 0; i < sectionCount; i++)
        {
            fs.Position = sectionTable + i * 40 + 8;
            uint vsize = br.ReadUInt32();
            uint va = br.ReadUInt32();
            uint rawSize = br.ReadUInt32();
            uint raw = br.ReadUInt32();
            sections[i] = (va, Math.Max(vsize, rawSize), raw);
        }

        long Off(uint rva)
        {
            foreach (var s in sections)
            {
                if (rva >= s.Va && rva < s.Va + s.Size) return rva - s.Va + s.Raw;
            }

            return -1;
        }

        long table = Off(importRva);
        if (table < 0) return names;
        for (int i = 0; i < 256; i++)
        {
            long d = table + i * 20L;
            if (d + 20 > fs.Length) break;
            fs.Position = d + 12;
            uint nameRva = br.ReadUInt32();
            if (nameRva == 0) break;
            long no = Off(nameRva);
            if (no < 0 || no >= fs.Length) continue;
            fs.Position = no;
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < 64; k++)
            {
                int c = fs.ReadByte();
                if (c <= 0) break;
                sb.Append((char)c);
            }

            names.Add(sb.ToString());
        }

        return names;
    }
}
