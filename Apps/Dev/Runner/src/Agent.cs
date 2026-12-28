namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The runner at work: asks Dev for jobs and carries them out.
/// </summary>
internal interface IAgent
{
    /// <summary>Works until stopped, or until a newer runner was installed.</summary>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>A task that completes when it stops.</returns>
    Task Run(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="client">Talks to Dev.</param>
/// <param name="copies">The local copies.</param>
/// <param name="actions">Runs actions.</param>
/// <param name="work">Runs AI work.</param>
/// <param name="worker">The local worker.</param>
/// <param name="updater">Installs newer runners.</param>
/// <param name="log">Where problems are written.</param>
internal sealed class Agent(IDevClient client, ICopyStore copies, IActionRunner actions, IWorkRunner work, ILocalWorker worker, IUpdater updater, TextWriter log) : IAgent
{
    private readonly ConcurrentDictionary<string, (CancellationTokenSource Cancel, Task Work)> active = new();

    private readonly List<Task> answering = [];

    /// <inheritdoc />
    public async Task Run(CancellationToken cancellation = default)
    {
        (bool ready, string? problem) = (false, null);
        DateTimeOffset checkedAt = DateTimeOffset.MinValue;
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                if (!OperatingSystem.IsWindows() && DateTimeOffset.UtcNow - checkedAt > TimeSpan.FromMinutes(5))
                {
                    (ready, problem) = await Isolation(cancellation);
                    checkedAt = DateTimeOffset.UtcNow;
                }

                RunnerJobs jobs = await client.Send(new PollJobs
                {
                    IsIsolationReady = ready,
                    IsolationProblem = OperatingSystem.IsWindows() ? "Local engines run on Linux only." : problem,
                    Version = updater.Version,
                    ActiveJobIds = [.. active.Keys],
                }, cancellation);
                foreach (RunnerJob job in jobs.Jobs)
                {
                    await Take(job, cancellation);
                }

                answering.RemoveAll(answer => answer.IsCompleted);
                answering.AddRange(jobs.ModelQueries.Select(query => Task.Run(() => Answer(query, cancellation), CancellationToken.None)));

                if (active.IsEmpty && await updater.Update(jobs.Version, jobs.DownloadUrl, cancellation))
                {
                    return;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException && !cancellation.IsCancellationRequested)
            {
                log.WriteLine($"{DateTimeOffset.Now:u} {exception.Message}");
                await Task.Delay(TimeSpan.FromSeconds(10), cancellation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        foreach ((CancellationTokenSource cancel, Task running) in active.Values)
        {
            await cancel.CancelAsync();
            await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await Task.WhenAll(answering).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private async Task<(bool Ready, string? Problem)> Isolation(CancellationToken cancellation)
    {
        try
        {
            IsolationSetup setup = await worker.Send(new CheckIsolation(), cancellation);
            return (setup.IsReady, setup.IsReady ? null : string.Join(" ", setup.Checks.Where(check => !check.IsMet).Select(check => $"{check.Name}: {check.Detail}")));
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            return (false, exception.Message);
        }
    }

    private async Task Take(RunnerJob job, CancellationToken cancellation)
    {
        switch (job.Kind)
        {
            case RunnerJobKind.Pause or RunnerJobKind.Stop or RunnerJobKind.Send:
                await work.Control(job, cancellation);
                break;
            case RunnerJobKind.Cancel:
                if (job.TargetJobId is { } target && active.TryGetValue(target, out (CancellationTokenSource Cancel, Task Work) running))
                {
                    await running.Cancel.CancelAsync();
                }

                break;
            default:
                CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                active[job.Id] = (cancel, Task.Run(() => Carry(job, cancel), CancellationToken.None));
                break;
        }
    }

    // Dev asks what this computer's providers offer, for the local engines set up on it.
    private async Task Answer(ModelQuery query, CancellationToken cancellation)
    {
        ModelList models;
        try
        {
            models = OperatingSystem.IsWindows()
                ? new() { Problem = "Local engines run on Linux only." }
                : await worker.Send(new ListProviderModels { Provider = query.Provider, ApiKey = query.ApiKey, Server = query.Server, Place = query.Place }, cancellation);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            models = new() { Problem = exception.Message };
        }

        try
        {
            await client.Send(new ReportModels { QueryId = query.Id, Models = models }, cancellation);
        }
        catch (HttpRequestException exception)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} {exception.Message}");
        }
    }

    private async Task Carry(RunnerJob job, CancellationTokenSource cancel)
    {
        try
        {
            SourceManifest manifest = await client.Send(new GetSourceManifest { JobId = job.Id }, cancel.Token);
            using ICopy copy = await copies.Prepare(job, manifest, cancel.Token);
            if (job.Kind == RunnerJobKind.Action)
            {
                await actions.Run(job, copy, cancel.Token);
            }
            else
            {
                await work.Run(job, manifest, copy, cancel.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            // Whatever goes wrong with one job is that job's result, not the end of the runner.
            log.WriteLine($"{DateTimeOffset.Now:u} Job {job.Id} failed. {exception}");
            try
            {
                await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = exception.Message }, CancellationToken.None);
            }
            catch (HttpRequestException)
            {
            }
        }
        finally
        {
            // The entry goes once the task has been recorded, which it has by the time it gets here.
            await Task.Yield();
            active.TryRemove(job.Id, out _);
            cancel.Dispose();
        }
    }
}
