if (WorkerOptions.Read() is not { } options)
{
    await Console.Error.WriteLineAsync($"Dev's worker is started by the portal, which sets {WorkerEnvironment.Socket} and {WorkerEnvironment.Data}.");
    return 1;
}

await using WebApplication app = WorkerHost.Build(options);
await app.RunAsync();
return 0;
