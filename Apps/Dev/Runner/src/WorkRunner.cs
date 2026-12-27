namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Runs AI work with a local engine: the change is brought to the local worker, which isolates and runs it, and what
/// it altered is sent back.
/// </summary>
internal interface IWorkRunner
{
    /// <summary>Runs the work and tells Dev how it went.</summary>
    /// <param name="job">The job.</param>
    /// <param name="manifest">The files of the job.</param>
    /// <param name="copy">The copy holding them.</param>
    /// <param name="cancellation">Stops the work and reports nothing.</param>
    /// <returns>A task that completes once Dev knows.</returns>
    Task Run(RunnerJob job, SourceManifest manifest, ICopy copy, CancellationToken cancellation = default);

    /// <summary>Pauses, stops or adds to work under way.</summary>
    /// <param name="control">The job saying what.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the worker was told.</returns>
    Task Control(RunnerJob control, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="client">Talks to Dev.</param>
/// <param name="worker">The local worker.</param>
internal sealed class WorkRunner(RunnerPaths paths, IDevClient client, ILocalWorker worker) : IWorkRunner
{
    private readonly SemaphoreSlim reading = new(1, 1);

    private readonly Dictionary<string, Queue<WorkerEvent>> waiting = [];

    private long seen;

    /// <inheritdoc />
    public async Task Run(RunnerJob job, SourceManifest manifest, ICopy copy, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = "Local engines run on Linux only.", IsUnprompted = true }, cancellation);
            return;
        }

        string export = Path.Combine(paths.Temporary, job.Id);
        try
        {
            SuiteRef suite = new() { Id = job.SuiteId, Location = Path.Combine(paths.Suites, job.SuiteId) };
            string change = job.SessionKey ?? job.Id;
            Directory.CreateDirectory(suite.Location);
            List<ProductSource> products = [];
            foreach (string name in job.Products)
            {
                ProductSource product = new() { ProductId = products.Count == 0 ? job.ProductId : $"{job.ProductId}-{products.Count}", Name = name, LineId = $"line-{change}" };
                await worker.Send(new ImportFolder { Suite = suite, ProductId = product.ProductId, LineId = product.LineId, Folder = paths.Within(copy.Folder, name) }, cancellation);
                if (products.Count == 0)
                {
                    await worker.Send(new ImportFolder { Suite = suite, ProductId = product.ProductId, LineId = product.LineId, ChangeId = change, Folder = paths.Within(copy.Folder, name) }, cancellation);
                }

                products.Add(product);
            }

            await worker.Send(new StartJob
            {
                JobId = job.Id,
                Kind = JobKind.Work,
                Suite = suite,
                ChangeId = change,
                Product = products[0],
                Uses = [.. products.Skip(1)],
                Engine = new EngineSpec
                {
                    EngineId = "local",
                    Provider = Enum.TryParse(job.Provider, true, out ProviderKind provider) ? provider : ProviderKind.Claude,
                    ApiKey = job.ApiKey,
                    Server = job.Server,
                    Model = job.Model,
                    Effort = job.Effort,
                },
                Prompt = job.Prompt ?? string.Empty,
                Instructions = job.Instructions ?? string.Empty,
                History = job.History,
            }, cancellation);

            WorkerEvent end = await Follow(job.Id, cancellation);
            await SendBack(job, manifest, suite, products[0], change, end, export, cancellation);
        }
        catch (OperationCanceledException)
        {
            await worker.Send(new CancelJob { JobId = job.Id }, CancellationToken.None);
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException)
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = exception.Message, IsUnprompted = true }, CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(export))
            {
                Directory.Delete(export, true);
            }
        }
    }

    /// <inheritdoc />
    public async Task Control(RunnerJob control, CancellationToken cancellation = default)
    {
        string target = control.TargetJobId ?? string.Empty;
        if (control.Kind == RunnerJobKind.Send)
        {
            await worker.Send(new SendToJob { JobId = target, Text = control.Prompt ?? string.Empty }, cancellation);
        }
        else
        {
            await worker.Send(new PauseJob { JobId = target, Hard = control.Kind == RunnerJobKind.Stop }, cancellation);
        }
    }

    // Reads the worker's events until the job ends, passing on what the AI says on the way.
    private async Task<WorkerEvent> Follow(string jobId, CancellationToken cancellation)
    {
        long tokens = 0;
        while (true)
        {
            foreach (WorkerEvent item in await Next(jobId, cancellation))
            {
                tokens += item.Tokens;
                switch (item.Kind)
                {
                    case WorkerEventKind.Status:
                        await client.Send(new ReportJob { JobId = jobId, Status = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Output:
                        await client.Send(new ReportJob { JobId = jobId, Output = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Completed or WorkerEventKind.Paused or WorkerEventKind.Failed or WorkerEventKind.LimitReached:
                        return item with { Tokens = tokens };
                    default:
                        break;
                }
            }
        }
    }

    // One reader at a time takes events from the worker and sorts them by job, so that jobs running at once all see theirs.
    private async Task<IReadOnlyList<WorkerEvent>> Next(string jobId, CancellationToken cancellation)
    {
        while (true)
        {
            await reading.WaitAsync(cancellation);
            try
            {
                if (waiting.TryGetValue(jobId, out Queue<WorkerEvent>? queued) && queued.Count > 0)
                {
                    List<WorkerEvent> taken = [.. queued];
                    queued.Clear();
                    return taken;
                }

                using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                limit.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    foreach (WorkerEvent item in (await worker.Send(new GetEvents { After = seen }, limit.Token)).Events)
                    {
                        seen = Math.Max(seen, item.Number);
                        if (!waiting.TryGetValue(item.JobId, out Queue<WorkerEvent>? queue))
                        {
                            waiting[item.JobId] = queue = new Queue<WorkerEvent>();
                        }

                        queue.Enqueue(item);
                    }
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                }
            }
            finally
            {
                reading.Release();
            }

            await Task.Delay(50, cancellation);
        }
    }

    private async Task SendBack(RunnerJob job, SourceManifest manifest, SuiteRef suite, ProductSource product, string change, WorkerEvent end, string export, CancellationToken cancellation)
    {
        await worker.Send(new Checkpoint { Suite = suite, ProductId = product.ProductId, ChangeId = change, Title = change }, cancellation);
        SourceManifest after = await worker.Send(new ExportSources
        {
            Suite = suite,
            Sources = [new TreeSource { Name = product.Name, Tree = new TreeRef { ProductId = product.ProductId, ChangeId = change } }],
            Destination = export,
        }, cancellation);

        Dictionary<string, SourceFile> before = manifest.Files.Where(file => file.Product == product.Name).ToDictionary(file => file.Path);
        List<SourceFile> changed = [.. after.Files.Where(file => !before.TryGetValue(file.Path, out SourceFile? old) || old.Sha256 != file.Sha256 || old.IsExecutable != file.IsExecutable)];
        HashSet<string> remaining = [.. after.Files.Select(file => file.Path)];
        foreach (SourceFile file in changed)
        {
            await client.Upload(job.Id, file.Path, paths.Within(Path.Combine(export, product.Name), file.Path), cancellation);
        }

        await client.Send(new FinishJob
        {
            JobId = job.Id,
            Success = end.Kind is WorkerEventKind.Completed or WorkerEventKind.Paused,
            Error = end.Kind is WorkerEventKind.Failed or WorkerEventKind.LimitReached ? end.Text : null,
            Summary = end.Kind == WorkerEventKind.Completed ? end.Text : null,
            Paused = end.Kind is WorkerEventKind.Paused or WorkerEventKind.LimitReached,
            Changed = changed,
            Deleted = [.. before.Keys.Where(path => !remaining.Contains(path))],
            Tokens = end.Tokens,
            IsUnprompted = end.IsUnprompted,
        }, cancellation);
    }
}
