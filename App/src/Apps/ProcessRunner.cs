namespace Markwardt.Portal;

/// <summary>
/// Runs apps as children of the portal, for development: they end when the portal does.
/// </summary>
internal sealed class ProcessRunner(ILogger<ProcessRunner> logger) : IAppRunner, IDisposable
{
    private readonly ConcurrentDictionary<string, Child> children = new();

    /// <summary>Gets how long a crashed app waits before it is started again.</summary>
    public TimeSpan RestartDelay { get; init; } = TimeSpan.FromSeconds(3);

    /// <inheritdoc />
    public async Task Start(AppLaunch launch, CancellationToken cancellation = default)
    {
        await Stop(launch.Id, cancellation);
        Child child = new(launch);
        children[launch.Id] = child;
        child.Loop = Task.Run(() => Keep(child), CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task Stop(string id, CancellationToken cancellation = default)
    {
        if (children.TryRemove(id, out Child? child))
        {
            await child.Stopping.CancelAsync();
            await child.Loop.WaitAsync(cancellation);
        }
    }

    /// <inheritdoc />
    public Task Remove(string id, CancellationToken cancellation = default)
        => Stop(id, cancellation);

    /// <inheritdoc />
    public Task<AppState> State(string id, CancellationToken cancellation = default)
        => Task.FromResult(children.TryGetValue(id, out Child? child) ? child.State : AppState.Stopped);

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (string id in children.Keys.ToList())
        {
            if (children.TryRemove(id, out Child? child))
            {
                child.Stopping.Cancel();
                child.Loop.Wait(TimeSpan.FromSeconds(10));
            }
        }
    }

    private async Task Keep(Child child)
    {
        CancellationToken stopping = child.Stopping.Token;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await Run(child, stopping);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "App {Id} could not be run.", child.Launch.Id);
                child.State = AppState.Failed;
                return;
            }

            child.State = AppState.Restarting;
            await Task.Delay(RestartDelay, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        child.State = AppState.Stopped;
    }

    private async Task Run(Child child, CancellationToken stopping)
    {
        ProcessStartInfo start = new(child.Launch.Dotnet, [child.Launch.Entry]) { WorkingDirectory = child.Launch.Folder, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("ASPNETCORE_URLS");
        foreach ((string name, string value) in child.Launch.Variables)
        {
            start.Environment[name] = value;
        }

        await using StreamWriter log = new(new FileStream(child.Launch.LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
        using Process process = new() { StartInfo = start };
        DataReceivedEventHandler write = (_, line) =>
        {
            if (line.Data is not null)
            {
                lock (log)
                {
                    log.WriteLine(line.Data);
                }
            }
        };
        process.OutputDataReceived += write;
        process.ErrorDataReceived += write;
        process.Start();
        child.State = AppState.Running;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(stopping);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }

    private sealed class Child(AppLaunch launch)
    {
        public AppLaunch Launch { get; } = launch;

        public CancellationTokenSource Stopping { get; } = new();

        public Task Loop { get; set; } = Task.CompletedTask;

        public AppState State { get; set; } = AppState.Running;
    }
}
