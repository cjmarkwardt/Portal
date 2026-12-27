namespace Markwardt.Portal.OpenFixture.Worker;

/// <summary>
/// A worker that says who it is to whoever connects to its socket.
/// </summary>
internal static class Program
{
    /// <summary>Runs the worker until it is told to stop.</summary>
    public static async Task Main(string[] args)
    {
        string socket = Environment.GetEnvironmentVariable("PORTAL_WORKER_SOCKET")!;
        string data = Environment.GetEnvironmentVariable("PORTAL_WORKER_DATA")!;
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.ListenUnixSocket(socket));
        await using WebApplication app = builder.Build();
        app.MapGet("/", () => new { Process = Environment.ProcessId, Data = data, Program = typeof(Program).Assembly.Location });
        Console.WriteLine("The fixture's worker started.");
        await app.RunAsync();
    }
}
