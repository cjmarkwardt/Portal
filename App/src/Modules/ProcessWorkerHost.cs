namespace Markwardt.Portal;

/// <summary>
/// Runs workers as processes of the portal, which end with it: for a portal that systemd does not run.
/// </summary>
internal sealed class ProcessWorkerHost(IAppFolders folders, ICommandRunner commands, TimeProvider time, ILogger<ProcessWorkerHost> logger) : IWorkerHost, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Running> running = new();

    private readonly SemaphoreSlim changing = new(1, 1);

    /// <inheritdoc />
    public async Task Start(WorkerSpec worker, CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        try
        {
            if (running.TryGetValue(worker.Id, out Running? current))
            {
                if (current.Worker.Program == worker.Program && current.Worker.Socket == worker.Socket && !current.Ended.IsCompleted)
                {
                    return;
                }

                await End(worker.Id);
            }

            Running started = new(worker);
            running[worker.Id] = started;
            TaskCompletionSource first = new(TaskCreationOptions.RunContinuationsAsynchronously);
            started.Ended = Keep(started, first);
            await first.Task;
        }
        finally
        {
            changing.Release();
        }
    }

    /// <inheritdoc />
    public async Task Stop(string id, CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        try
        {
            await End(id);
        }
        finally
        {
            changing.Release();
        }
    }

    /// <inheritdoc />
    public Task Remove(string id, CancellationToken cancellation = default)
        => Stop(id, cancellation);

    /// <inheritdoc />
    public async Task Shutdown(CancellationToken cancellation = default)
    {
        foreach (string id in running.Keys)
        {
            await Stop(id, cancellation);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
        => await Shutdown();

    private async Task End(string id)
    {
        if (running.TryRemove(id, out Running? instance))
        {
            await instance.Stopping.CancelAsync();
            await instance.Ended;
            instance.Stopping.Dispose();
        }
    }

    // Runs the program again whenever it ends, until it is told to stop.
    private async Task Keep(Running instance, TaskCompletionSource first)
    {
        WorkerSpec worker = instance.Worker;
        CancellationToken stopping = instance.Stopping.Token;
        ModuleLog log = new(folders.Log(worker.Id), time);
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                File.Delete(worker.Socket);
                ProcessStartInfo start = new(worker.Runtime, [worker.Program]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = worker.Data };
                foreach ((string name, string value) in worker.Environment)
                {
                    start.Environment[name] = value;
                }

                using Process process = Process.Start(start) ?? throw new InvalidOperationException("The worker did not start.");
                process.OutputDataReceived += (_, line) => Note(log, "information", line.Data);
                process.ErrorDataReceived += (_, line) => Note(log, "error", line.Data);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                first.TrySetResult();
                try
                {
                    await process.WaitForExitAsync(stopping);
                    log.Write("error", "Portal", $"The worker ended with code {process.ExitCode} and is started again.");
                }
                catch (OperationCanceledException)
                {
                    await Terminate(process);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                log.Write("error", "Portal", $"The worker could not be run.\n{exception}");
                logger.LogWarning("The worker of {Id} could not be run: {Reason}", worker.Id, exception.Message);
                first.TrySetException(new PortalException($"The worker did not start: {exception.Message}", exception));
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    // Asks first, so that the worker can put its work in order.
    private async Task Terminate(Process process)
    {
        await commands.Run("kill", ["-TERM", process.Id.ToString(CultureInfo.InvariantCulture)]);
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }
    }

    private void Note(ModuleLog log, string level, string? line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            log.Write(level, "Worker", line);
        }
    }

    private sealed class Running(WorkerSpec worker)
    {
        public WorkerSpec Worker => worker;

        public CancellationTokenSource Stopping { get; } = new();

        public Task Ended { get; set; } = Task.CompletedTask;
    }
}
