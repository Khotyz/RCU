using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using RedControlUtility.Models;
using RedControlUtility.Services;
using RedControlUtility.Services.Adlx;

namespace RedControlUtility.Linux;

public static class HelperPaths
{
    public const string DefaultSocket = "/run/rcu/rcu.sock";
    public const string DefaultStateDir = "/var/lib/rcu";
    public const string DefaultConfig = "/etc/rcu/helper.conf";

    public static string Socket => Environment.GetEnvironmentVariable("RCU_SOCKET") ?? DefaultSocket;
    public static string StateDir => Environment.GetEnvironmentVariable("RCU_STATE_DIR") ?? DefaultStateDir;
    public static string Config => Environment.GetEnvironmentVariable("RCU_CONFIG") ?? DefaultConfig;
}

public static class HelperOps
{
    public const string Hello = "hello";
    public const string Apply = "apply";
    public const string Reset = "reset";
    public const string Status = "status";
    public const string Forget = "forget";
    public const string FanAuto = "fan-auto";
    public const string FanManual = "fan-manual";
}

public sealed class HelperRequest
{
    public string Op { get; set; } = string.Empty;
    public string? Card { get; set; }
    public TuningSettings? Tuning { get; set; }
    public bool Persist { get; set; } = true;
    public int? Percent { get; set; }
}

public sealed class HelperItem
{
    public string Feature { get; set; } = string.Empty;
    public AdlxResult Result { get; set; }
}

public sealed class HelperResponse
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public string? Version { get; set; }
    public List<HelperItem> Items { get; set; } = new();
    public List<string> Cards { get; set; } = new();
    public TuningSettings? Saved { get; set; }
    public bool SoftwareFan { get; set; }
    public bool SafeMode { get; set; }

    public ApplyReport ToReport()
    {
        var report = new ApplyReport();
        foreach (var i in Items) report.Add(i.Feature, i.Result);
        return report;
    }

    public static HelperResponse From(ApplyReport report, bool softwareFan = false)
    {
        var r = new HelperResponse { Ok = report.Items.Count == 0 || report.Items.Any(i => i.Result.Succeeded()), SoftwareFan = softwareFan };
        foreach (var (feature, result) in report.Items) r.Items.Add(new HelperItem { Feature = feature, Result = result });
        return r;
    }

    public static HelperResponse Fail(string error) => new() { Ok = false, Error = error };
}

public static class HelperJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}

public sealed class HelperClient
{
    private readonly string _socket;

    public HelperClient(string? socket = null)
    {
        _socket = socket ?? HelperPaths.Socket;
    }

    public bool Exists => File.Exists(_socket);

    public async Task<HelperResponse> CallAsync(HelperRequest request, CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(_socket)) return HelperResponse.Fail("helper-missing");
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(_socket), timeout.Token);
            using var stream = new NetworkStream(socket, false);
            byte[] data = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, HelperJson.Options) + "\n");
            await stream.WriteAsync(data, timeout.Token);
            await stream.FlushAsync(timeout.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line = await reader.ReadLineAsync(timeout.Token);
            if (string.IsNullOrWhiteSpace(line)) return HelperResponse.Fail("empty-response");
            return JsonSerializer.Deserialize<HelperResponse>(line, HelperJson.Options) ?? HelperResponse.Fail("bad-response");
        }
        catch (OperationCanceledException)
        {
            return HelperResponse.Fail("timeout");
        }
        catch (Exception ex)
        {
            LogService.Warn($"Helper call {request.Op}: {ex.Message}");
            return HelperResponse.Fail(ex is SocketException { SocketErrorCode: SocketError.AccessDenied } ? "denied" : "unreachable");
        }
    }
}
