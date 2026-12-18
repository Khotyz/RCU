using System.Net.Sockets;

namespace RedControlUtility.Linux.Helper;

public sealed class PeerAuth
{
    private const int SolSocket = 1;
    private const int SoPeerCred = 17;

    private readonly HashSet<string> _groups;
    private readonly HashSet<string> _users;

    public PeerAuth(string configPath)
    {
        _groups = new HashSet<string>(new[] { "rcu", "wheel", "sudo" }, StringComparer.Ordinal);
        _users = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(configPath)) return;
            foreach (string raw in File.ReadAllLines(configPath))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.Length == 0 || line[0] == '#' || eq < 0) continue;
                string key = line[..eq].Trim();
                var values = line[(eq + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (key == "allowed_groups") { _groups.Clear(); foreach (string v in values) _groups.Add(v); }
                else if (key == "allowed_users") foreach (string v in values) _users.Add(v);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"config: {ex.Message}");
        }
    }

    public bool TryGetUid(Socket socket, out uint uid)
    {
        uid = uint.MaxValue;
        try
        {
            var buffer = new byte[12];
            socket.GetRawSocketOption(SolSocket, SoPeerCred, buffer);
            uid = BitConverter.ToUInt32(buffer, 4);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool IsAllowed(uint uid)
    {
        if (uid == 0) return true;
        try
        {
            string? user = null;
            uint primary = uint.MaxValue;
            foreach (string line in File.ReadLines("/etc/passwd"))
            {
                var f = line.Split(':');
                if (f.Length >= 4 && uint.TryParse(f[2], out uint id) && id == uid)
                {
                    user = f[0];
                    uint.TryParse(f[3], out primary);
                    break;
                }
            }

            if (user == null) return false;
            if (_users.Contains(user)) return true;
            foreach (string line in File.ReadLines("/etc/group"))
            {
                var f = line.Split(':');
                if (f.Length < 4 || !_groups.Contains(f[0])) continue;
                if (uint.TryParse(f[2], out uint gid) && gid == primary) return true;
                if (f[3].Split(',', StringSplitOptions.RemoveEmptyEntries).Contains(user, StringComparer.Ordinal)) return true;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"auth: {ex.Message}");
        }

        return false;
    }
}
