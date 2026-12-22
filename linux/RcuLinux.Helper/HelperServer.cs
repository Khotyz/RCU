using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.Helper;

public sealed class HelperServer
{
    public const string Version = "0.4.1";

    private readonly object _gate = new();
    private readonly string _socketPath;
    private readonly PeerAuth _auth;
    private readonly StateStore _state;
    private readonly FanController _fans = new();
    private IReadOnlyList<AmdGpu> _gpus = Array.Empty<AmdGpu>();
    private DateTime _lastApply = DateTime.MinValue;
    private bool _safeMode;
    private Socket? _listener;
    private Timer? _drift;
    private Timer? _pendingTimer;

    public HelperServer(string socketPath, string stateDir, string configPath)
    {
        _socketPath = socketPath;
        _auth = new PeerAuth(configPath);
        _state = new StateStore(stateDir);
    }

    public void Start(CancellationToken ct)
    {
        _gpus = AmdGpu.Discover();
        Console.WriteLine($"rcu-helper {Version}: {_gpus.Count} AMD GPU(s) found");
        RestoreSaved();

        string dir = Path.GetDirectoryName(_socketPath) ?? "/run/rcu";
        Directory.CreateDirectory(dir);
        if (File.Exists(_socketPath)) File.Delete(_socketPath);
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _listener.Bind(new UnixDomainSocketEndPoint(_socketPath));
        File.SetUnixFileMode(_socketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
        _listener.Listen(16);
        _drift = new Timer(_ => CheckDrift(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        _ = Task.Run(() => AcceptLoop(ct));
    }

    public void Stop()
    {
        try
        {
            _drift?.Dispose();
            _pendingTimer?.Dispose();
            _listener?.Close();
            _fans.StopAll(_gpus);
            if (File.Exists(_socketPath)) File.Delete(_socketPath);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"stop: {ex.Message}");
        }
    }

    private void RestoreSaved()
    {
        var saved = _state.All();
        if (saved.Count == 0) return;
        if (_state.PendingExists)
        {
            _safeMode = true;
            _state.ClearPending();
            Console.Error.WriteLine("The previous apply did not finish cleanly. Saved settings were not restored.");
            return;
        }

        _state.MarkPending();
        foreach (var (card, tuning) in saved)
        {
            var gpu = _gpus.FirstOrDefault(g => g.Card == card);
            if (gpu != null) ApplyTo(gpu, tuning, false);
        }

        _pendingTimer = new Timer(_ => _state.ClearPending(), null, TimeSpan.FromSeconds(60), Timeout.InfiniteTimeSpan);
    }

    private HelperResponse ApplyTo(AmdGpu gpu, TuningSettings tuning, bool persist)
    {
        lock (_gate)
        {
            var applier = new TuningApplier(gpu);
            var report = applier.Apply(tuning);
            bool software = applier.NeedsSoftwareFan(tuning);
            if (software) _fans.Start(gpu, tuning.FanCurve!);
            else if (tuning.FanCurve is { Count: > 0 } || _fans.IsActive(gpu.Card)) _fans.Stop(gpu.Card, false);
            _lastApply = DateTime.UtcNow;
            if (persist && report.Items.Any(i => i.Result.Succeeded())) _state.Set(gpu.Card, tuning);
            return HelperResponse.From(report, software);
        }
    }

    private void CheckDrift()
    {
        try
        {
            if (_safeMode || (DateTime.UtcNow - _lastApply).TotalSeconds < 10) return;
            foreach (var (card, wanted) in _state.All())
            {
                var gpu = _gpus.FirstOrDefault(g => g.Card == card);
                if (gpu == null) continue;
                var now = gpu.ReadTuning();
                bool drift = (wanted.GpuMinMhz != null && wanted.GpuMinMhz != now.GpuMinMhz) ||
                    (wanted.GpuMaxMhz != null && wanted.GpuMaxMhz != now.GpuMaxMhz) ||
                    (wanted.VramMaxMhz != null && wanted.VramMaxMhz != now.VramMaxMhz) ||
                    (wanted.VoltageOffsetMv != null && wanted.VoltageOffsetMv != now.VoltageOffsetMv) ||
                    (wanted.PowerLimitPercent != null && now.PowerLimitPercent != null && Math.Abs(wanted.PowerLimitPercent.Value - now.PowerLimitPercent.Value) > 1);
                if (drift)
                {
                    Console.WriteLine($"{card}: settings were reset by the driver, applying again");
                    ApplyTo(gpu, wanted, false);
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"drift: {ex.Message}");
        }
    }

    private async Task AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptAsync(ct);
                _ = Task.Run(() => Serve(client));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"accept: {ex.Message}");
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }

    private async Task Serve(Socket client)
    {
        using (client)
        {
            HelperResponse response;
            try
            {
                if (!_auth.TryGetUid(client, out uint uid) || !_auth.IsAllowed(uid))
                {
                    response = HelperResponse.Fail("denied");
                }
                else
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    using var stream = new NetworkStream(client, false);
                    string? line = await ReadLine(stream, cts.Token);
                    var request = string.IsNullOrWhiteSpace(line) ? null : JsonSerializer.Deserialize<HelperRequest>(line, HelperJson.Options);
                    response = request == null ? HelperResponse.Fail("bad-request") : Handle(request);
                    byte[] data = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(response, HelperJson.Options) + "\n");
                    await stream.WriteAsync(data, cts.Token);
                    return;
                }

                using var s = new NetworkStream(client, false);
                byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(response, HelperJson.Options) + "\n");
                await s.WriteAsync(bytes);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"serve: {ex.Message}");
            }
        }
    }

    private static async Task<string?> ReadLine(NetworkStream stream, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var buffer = new byte[1024];
        while (sb.Length < 65536)
        {
            int n = await stream.ReadAsync(buffer, ct);
            if (n == 0) break;
            sb.Append(Encoding.UTF8.GetString(buffer, 0, n));
            if (sb.ToString().Contains('\n')) break;
        }

        string text = sb.ToString();
        int nl = text.IndexOf('\n');
        return nl >= 0 ? text[..nl] : text;
    }

    private HelperResponse Handle(HelperRequest r)
    {
        if (r.Op == HelperOps.Hello)
        {
            return new HelperResponse { Ok = true, Version = Version, Cards = _gpus.Select(g => g.Card).ToList(), SafeMode = _safeMode };
        }

        var gpu = string.IsNullOrEmpty(r.Card) ? _gpus.FirstOrDefault() : _gpus.FirstOrDefault(g => g.Card == r.Card);
        if (gpu == null) return HelperResponse.Fail("no-gpu");

        switch (r.Op)
        {
            case HelperOps.Apply:
                if (r.Tuning == null) return HelperResponse.Fail("bad-request");
                _safeMode = false;
                if (r.Persist) _state.MarkPending();
                var result = ApplyTo(gpu, r.Tuning, r.Persist);
                if (r.Persist) _pendingTimer = new Timer(_ => _state.ClearPending(), null, TimeSpan.FromSeconds(60), Timeout.InfiniteTimeSpan);
                return result;
            case HelperOps.Reset:
                lock (_gate)
                {
                    _fans.Stop(gpu.Card, false);
                    var report = new TuningApplier(gpu).Reset();
                    _state.Forget(gpu.Card);
                    _lastApply = DateTime.UtcNow;
                    return HelperResponse.From(report);
                }
            case HelperOps.Status:
                return new HelperResponse { Ok = true, Version = Version, Saved = _state.Get(gpu.Card), SoftwareFan = _fans.IsActive(gpu.Card), SafeMode = _safeMode, Cards = _gpus.Select(g => g.Card).ToList() };
            case HelperOps.Forget:
                _state.Forget(gpu.Card);
                return new HelperResponse { Ok = true };
            case HelperOps.FanAuto:
                lock (_gate)
                {
                    _fans.Stop(gpu.Card, false);
                    return new HelperResponse { Ok = new TuningApplier(gpu).SetFanAuto() == RedControlUtility.Services.Adlx.AdlxResult.Ok };
                }
            case HelperOps.FanManual:
                lock (_gate)
                {
                    _fans.Stop(gpu.Card, false);
                    return new HelperResponse { Ok = new TuningApplier(gpu).SetFanManual(r.Percent ?? 50) == RedControlUtility.Services.Adlx.AdlxResult.Ok };
                }
            default:
                return HelperResponse.Fail("unknown-op");
        }
    }
}
