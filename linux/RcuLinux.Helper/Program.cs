using System.Runtime.InteropServices;
using RedControlUtility.Linux;
using RedControlUtility.Linux.Helper;

string socket = HelperPaths.Socket;
string state = HelperPaths.StateDir;
string config = HelperPaths.Config;
for (int i = 0; i + 1 < args.Length; i += 2)
{
    if (args[i] == "--socket") socket = args[i + 1];
    else if (args[i] == "--state-dir") state = args[i + 1];
    else if (args[i] == "--config") config = args[i + 1];
}

if (!Environment.IsPrivilegedProcess)
{
    Console.Error.WriteLine("rcu-helper needs root to write GPU settings. Running without it, writes will be refused.");
}

using var cts = new CancellationTokenSource();
var done = new ManualResetEventSlim(false);
var server = new HelperServer(socket, state, config);

void Shutdown()
{
    if (cts.IsCancellationRequested) return;
    cts.Cancel();
    server.Stop();
    done.Set();
}

using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => Shutdown());
using var intr = PosixSignalRegistration.Create(PosixSignal.SIGINT, _ => Shutdown());
AppDomain.CurrentDomain.ProcessExit += (_, _) => Shutdown();

try
{
    server.Start(cts.Token);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"start failed: {ex.Message}");
    return 1;
}

done.Wait();
return 0;
