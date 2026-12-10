using System.Globalization;
using DTrackSimulator;

// Standalone: dotnet run --project tests/DTrackSimulator -- [--port 8081] [--version 5.2.3] [--bulk 0] [--latency-ms 0] [--deprecate-findings]
string Arg(string name, string fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

if (args.Contains("--help"))
{
    Console.WriteLine("Dependency-Track REST API simulator. Options: --port N --version V --bulk N --latency-ms N --deprecate-findings");
    return 0;
}

var options = new SimulatorOptions
{
    Version = Arg("--version", "5.2.3"),
    BulkProjects = int.Parse(Arg("--bulk", "0"), CultureInfo.InvariantCulture),
    Latency = TimeSpan.FromMilliseconds(int.Parse(Arg("--latency-ms", "0"), CultureInfo.InvariantCulture)),
    DeprecateFindings = args.Contains("--deprecate-findings"),
};

await using var sim = await Simulator.StartAsync(options, $"http://127.0.0.1:{Arg("--port", "8081")}");
Console.WriteLine($"Dependency-Track simulator {options.Version} at {sim.BaseUrl}");
Console.WriteLine($"API keys: {SimulatorOptions.TeamKey} (team, all rights), {SimulatorOptions.ReadOnlyKey} (read only), {SimulatorOptions.PacKey} (service account, portfolio access control), {SimulatorOptions.ExpiredKey} (expired)");
Console.WriteLine("Ctrl+C to stop.");
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};
try
{
    await Task.Delay(Timeout.Infinite, stop.Token);
}
catch (OperationCanceledException)
{
}

return 0;
