string? socket = Environment.GetEnvironmentVariable(WorkerEnvironment.Socket);
string? data = Environment.GetEnvironmentVariable(WorkerEnvironment.Data);

if (string.IsNullOrEmpty(socket) || string.IsNullOrEmpty(data))
{
    await Console.Error.WriteLineAsync($"Dev's worker is started by the portal, which sets {WorkerEnvironment.Socket} and {WorkerEnvironment.Data}.");
    return 1;
}

WorkerOptions options = new()
{
    Socket = socket,
    Data = Path.GetFullPath(data),
    IsDirect = Environment.GetEnvironmentVariable(WorkerEnvironment.Sandbox) == "direct",
    IsRunner = Environment.GetEnvironmentVariable(WorkerEnvironment.Runner) == "1",
    IsStandIn = Environment.GetEnvironmentVariable(WorkerEnvironment.StandIn) == "1"
};

await using WebApplication app = WorkerHost.Build(options);
await app.RunAsync();
return 0;
