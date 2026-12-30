namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Runs AI work with a local engine: the change is brought to the local worker, which isolates and runs it, and what
/// it altered is sent back.
/// </summary>
internal interface IWorkRunner
{
    /// <summary>Runs the work and tells Dev how it went.</summary>
    /// <param name="registrationId">The registration it is for, whose engines, keys and sign-ins it uses.</param>
    /// <param name="client">Talks to Dev as that registration.</param>
    /// <param name="job">The job.</param>
    /// <param name="manifest">The files of the job.</param>
    /// <param name="copy">The copy holding them.</param>
    /// <param name="cancellation">Stops the work and reports nothing.</param>
    /// <returns>A task that completes once Dev knows.</returns>
    Task Run(string registrationId, IDevClient client, RunnerJob job, SourceManifest manifest, ICopy copy, CancellationToken cancellation = default);

    /// <summary>Pauses, stops or adds to work under way.</summary>
    /// <param name="client">Talks to Dev as the registration, for the files of an added prompt.</param>
    /// <param name="control">The job saying what.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the worker was told.</returns>
    Task Control(IDevClient client, RunnerJob control, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="worker">The local worker.</param>
/// <param name="accounts">The keys of engines.</param>
internal sealed class WorkRunner(RunnerPaths paths, ILocalWorker worker, IAccountStore accounts) : IWorkRunner
{
    private readonly TimeSpan usageEvery = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim reading = new(1, 1);

    private readonly Dictionary<string, Queue<WorkerEvent>> waiting = [];

    // The prompts sent to each job under way, and whether its work took them.
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, Task>> sent = new();

    private long seen;

    /// <inheritdoc />
    public async Task Run(string registrationId, IDevClient client, RunnerJob job, SourceManifest manifest, ICopy copy, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = "Engines run on Linux only.", IsUnprompted = true }, cancellation);
            return;
        }

        string export = Path.Combine(paths.Temporary, job.Id);
        sent[job.Id] = new();
        try
        {
            // Each account's suites are apart, so that no account's work sees another's files.
            SuiteRef suite = new() { Id = job.SuiteId, Location = paths.Within(Path.Combine(paths.Suites, registrationId), job.SuiteId) };
            EngineSpec engine = await accounts.Spec(registrationId, job, cancellation);
            string change = job.SessionKey ?? job.Id;
            Directory.CreateDirectory(suite.Location);
            List<ProductSource> products = [];
            foreach (string name in job.Folders)
            {
                ProductSource product = new() { ProductId = products.Count == 0 ? job.ProductId : $"{job.ProductId}-{products.Count}", Name = name, LineId = $"line-{change}" };
                await worker.Send(new ImportFolder { Suite = suite, ProductId = product.ProductId, LineId = product.LineId, Folder = paths.Within(copy.Folder, name) }, cancellation);
                if (products.Count == 0)
                {
                    // A new copy starts from what the last merged change of the line left, so that what was built is there.
                    await worker.Send(new ImportFolder { Suite = suite, ProductId = product.ProductId, LineId = product.LineId, ChangeId = change, Folder = paths.Within(copy.Folder, name), StartFrom = job.LineId }, cancellation);
                }

                products.Add(product);
            }

            // The worker has its own now, and the changed files come out of that.
            copy.Discard();

            IReadOnlyList<JobAttachment> attachments = await Fetch(client, job.Id, manifest.Attachments, cancellation);

            await worker.Send(new StartJob
            {
                JobId = job.Id,
                Kind = JobKind.Work,
                Suite = suite,
                ChangeId = change,
                Product = products[0],
                Uses = [.. products.Skip(1)],
                Engine = engine,
                Prompt = manifest.Prompt ?? job.Prompt ?? string.Empty,
                Instructions = job.Instructions ?? string.Empty,
                Attachments = attachments,
                History = job.History,
                Missed = job.Missed,
                Record = job.Record,
                MakesImages = job.MakesImages,
                Continue = job.Continue,
                Priority = job.Priority,
            }, cancellation);

            (WorkerEvent end, IReadOnlyList<UsageWindow> windows) = await Follow(client, job.Id, () => Snapshot(client, job, manifest, suite, products[0], change, $"{export}-snapshot", cancellation), cancellation);
            await SendBack(client, windows, job, manifest, suite, products[0], change, end, export, cancellation);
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
            sent.TryRemove(job.Id, out _);
            foreach (string folder in (string[])[export, $"{export}-snapshot", Attachments(job.Id)])
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task Control(IDevClient client, RunnerJob control, CancellationToken cancellation = default)
    {
        string target = control.TargetJobId ?? string.Empty;
        if (control.Kind == RunnerJobKind.Send)
        {
            Task taking = Join(client, target, control, cancellation);
            if (sent.TryGetValue(target, out ConcurrentDictionary<string, Task>? prompts))
            {
                prompts[control.Id] = taking;
            }

            await taking;
        }
        else
        {
            await worker.Send(new PauseJob { JobId = target, Hard = control.Kind == RunnerJobKind.Stop }, cancellation);
        }
    }

    private async Task Join(IDevClient client, string jobId, RunnerJob control, CancellationToken cancellation)
    {
        IReadOnlyList<JobAttachment> attachments = await Fetch(client, jobId, control.Attachments, cancellation);
        await worker.Send(new SendToJob { JobId = jobId, Text = control.Prompt ?? string.Empty, Attachments = attachments }, cancellation);
    }

    private string Attachments(string jobId)
        => Path.Combine(paths.Temporary, $"{jobId}-attachments");

    private async Task<IReadOnlyList<JobAttachment>> Fetch(IDevClient client, string jobId, IReadOnlyList<RunnerAttachment> files, CancellationToken cancellation)
    {
        List<JobAttachment> fetched = [];
        foreach (RunnerAttachment file in files)
        {
            string name = Path.GetFileName(file.Name) is { Length: > 0 } given && given is not ("." or "..") ? given : "file";
            string path = paths.Within(Attachments(jobId), $"{file.Id}/{name}");
            await client.Download(jobId, file.Id, path, cancellation: cancellation);
            fetched.Add(new() { Name = name, Path = path });
        }

        return fetched;
    }

    // Reads the worker's events until the job ends, passing on what the AI says on the way.
    private async Task<(WorkerEvent End, IReadOnlyList<UsageWindow> Windows)> Follow(IDevClient client, string jobId, Func<Task> snapshot, CancellationToken cancellation)
    {
        long tokens = 0;
        long told = 0;
        DateTimeOffset toldAt = DateTimeOffset.UtcNow;
        IReadOnlyList<UsageWindow> windows = [];
        using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        List<Task> images = [];
        Task taking = Task.CompletedTask;
        while (true)
        {
            foreach (WorkerEvent item in await Next(jobId, cancellation))
            {
                tokens += item.Tokens;
                windows = item.Windows.Count > 0 ? item.Windows : windows;
                switch (item.Kind)
                {
                    case WorkerEventKind.Queued when item.Text.Length > 0:
                        await client.Send(new ReportJob { JobId = jobId, Activity = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Started:
                        await client.Send(new ReportJob { JobId = jobId, Activity = "Working" }, cancellation);
                        break;
                    case WorkerEventKind.Status:
                        await client.Send(new ReportJob { JobId = jobId, Status = item.Text, Tokens = tokens - told, Windows = windows }, cancellation);
                        (told, toldAt) = (tokens, DateTimeOffset.UtcNow);
                        if (taking.IsCompleted)
                        {
                            taking = snapshot();
                        }

                        break;
                    case WorkerEventKind.Image when item.Image is { } image:
                        images.Add(MakeImage(client, jobId, image, ended.Token));
                        break;
                    case WorkerEventKind.Output:
                        await client.Send(new ReportJob { JobId = jobId, Output = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Completed or WorkerEventKind.Paused or WorkerEventKind.Failed or WorkerEventKind.LimitReached:
                        await ended.CancelAsync();
                        await Task.WhenAll([taking, .. images]).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                        return (item with { Tokens = tokens - told }, windows);
                    default:
                        break;
                }

                // Dev holds work to its engine's limit, so it hears of what is used while the work goes on.
                if ((tokens > told || item.Windows.Count > 0) && DateTimeOffset.UtcNow - toldAt >= usageEvery)
                {
                    await client.Send(new ReportJob { JobId = jobId, Tokens = tokens - told, Windows = windows }, cancellation);
                    (told, toldAt) = (tokens, DateTimeOffset.UtcNow);
                }
            }
        }
    }

    // The image engine may be on another runner, so Dev is asked, and asked again until it is made.
    private async Task MakeImage(IDevClient client, string jobId, ImageRequest image, CancellationToken cancellation)
    {
        ImageAnswer answer;
        try
        {
            do
            {
                answer = await client.Send(new MakeImage { JobId = jobId, Image = image }, cancellation);
            }
            while (!answer.IsDone);
        }
        catch (HttpRequestException exception)
        {
            answer = new() { IsDone = true, Problem = exception.Message };
        }

        await worker.Send(new AnswerImage { JobId = jobId, RequestId = image.Id, Images = answer.Images, Problem = answer.Problem }, cancellation);
    }

    // What was altered so far is sent with each status, so that little is lost if this computer goes.
    private async Task Snapshot(IDevClient client, RunnerJob job, SourceManifest manifest, SuiteRef suite, ProductSource product, string change, string export, CancellationToken cancellation)
    {
        try
        {
            (IReadOnlyList<SourceFile> changed, IReadOnlyList<string> deleted) = await Send(client, job, manifest, suite, product, change, export, true, cancellation);
            await client.Send(new ReportJob { JobId = job.Id, Changed = changed, Deleted = deleted }, cancellation);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException)
        {
            // The next one, or the end of the work, sends it all again.
        }
    }

    // Uploads what differs from what the work started with.
    private async Task<(IReadOnlyList<SourceFile> Changed, IReadOnlyList<string> Deleted)> Send(IDevClient client, RunnerJob job, SourceManifest manifest, SuiteRef suite, ProductSource product, string change, string export, bool isUnderWay, CancellationToken cancellation)
    {
        CheckpointResult kept = await worker.Send(new Checkpoint { Suite = suite, ProductId = product.ProductId, ChangeId = change, Title = change, IsUnderWay = isUnderWay }, cancellation);
        TreeRef tree = isUnderWay ? new() { ProductId = product.ProductId, Commit = kept.Commit } : new() { ProductId = product.ProductId, ChangeId = change };
        SourceManifest after = await worker.Send(new ExportSources
        {
            Suite = suite,
            Sources = [new TreeSource { Name = product.Name, Tree = tree }],
            Destination = export,
        }, cancellation);

        Dictionary<string, SourceFile> before = manifest.Files.Where(file => file.Product == product.Name).ToDictionary(file => file.Path);
        List<SourceFile> changed = [.. after.Files.Where(file => !before.TryGetValue(file.Path, out SourceFile? old) || old.Sha256 != file.Sha256 || old.IsExecutable != file.IsExecutable)];
        HashSet<string> remaining = [.. after.Files.Select(file => file.Path)];
        foreach (SourceFile file in changed)
        {
            await client.Upload(job.Id, file.Path, paths.Within(Path.Combine(export, product.Name), file.Path), cancellation);
        }

        return (changed, [.. before.Keys.Where(path => !remaining.Contains(path))]);
    }

    // The prompts the worker accepted; one it refused, such as after the work ended, is left for Dev to queue again.
    private async Task<IReadOnlyList<string>> Taken(string jobId)
    {
        if (!sent.TryGetValue(jobId, out ConcurrentDictionary<string, Task>? prompts))
        {
            return [];
        }

        await Task.WhenAll(prompts.Values).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return [.. prompts.Where(prompt => prompt.Value.IsCompletedSuccessfully).Select(prompt => prompt.Key)];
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

    private async Task SendBack(IDevClient client, IReadOnlyList<UsageWindow> windows, RunnerJob job, SourceManifest manifest, SuiteRef suite, ProductSource product, string change, WorkerEvent end, string export, CancellationToken cancellation)
    {
        (IReadOnlyList<SourceFile> changed, IReadOnlyList<string> deleted) = await Send(client, job, manifest, suite, product, change, export, false, cancellation);
        await client.Send(new FinishJob
        {
            JobId = job.Id,
            ResetsAt = end.ResetsAt,
            Joined = await Taken(job.Id),
            Success = end.Kind is WorkerEventKind.Completed or WorkerEventKind.Paused,
            Error = end.Kind is WorkerEventKind.Failed or WorkerEventKind.LimitReached ? end.Text : null,
            Summary = end.Kind == WorkerEventKind.Completed ? end.Text : null,
            Paused = end.Kind is WorkerEventKind.Paused or WorkerEventKind.LimitReached,
            Changed = changed,
            Deleted = deleted,
            Tokens = end.Tokens,
            Windows = windows,
            IsUnprompted = end.IsUnprompted,
        }, cancellation);
    }
}
