using Markwardt.Portal.Dev.StandIn;

/// <summary>
/// Has a worker that runs as a process of its own use the stand-in: .NET calls this before the program it starts when
/// <c>DOTNET_STARTUP_HOOKS</c> names this assembly. The name and the missing namespace are .NET's.
/// </summary>
internal static class StartupHook
{
    /// <summary>Runs the worker in place of its own entry point; any other program goes on as it is.</summary>
    public static void Initialize()
    {
        if (Assembly.GetEntryAssembly()?.GetName().Name == "Markwardt.Portal.Dev.Worker")
        {
            Run();
        }
    }

    // Apart, so that other programs need none of the assemblies this does.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run()
    {
        WorkerOptions options = WorkerOptions.Read() ?? throw new InvalidOperationException("The worker was not told where to work.");
        StandInScript script = new();
        using WebApplication app = WorkerHost.Build(options with { Prompter = script.Open });
        app.Run();
        Environment.Exit(0);
    }
}
