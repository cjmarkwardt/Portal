namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Runs AI work with a local engine: the change is brought to the local worker, which isolates and runs it, and what
/// it altered is pushed back.
/// </summary>
internal interface IWorkRunner
{
    /// <summary>Runs the work and tells Dev how it went.</summary>
    /// <param name="registrationId">The registration it is for, whose engines, keys and sign-ins it uses.</param>
    /// <param name="client">Talks to Dev as that registration.</param>
    /// <param name="job">The job.</param>
    /// <param name="cancellation">Stops the work and reports nothing.</param>
    /// <returns>Once Dev knows, whether the engine could be used at all.</returns>
    Task<bool> Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default);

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
/// <param name="servers">The commands that start model servers.</param>
/// <param name="feed">Follows the worker.</param>
/// <param name="fetcher">Fetches states.</param>
/// <param name="pusher">Sends the work.</param>
/// <param name="journals">Passes on what the AI asks of journals.</param>
/// <param name="images">Has the images made that the AI asks for.</param>
/// <param name="time">Says when what was altered is sent next.</param>
internal sealed class WorkRunner(RunnerPaths paths, ILocalWorker worker, IAccountStore accounts, IModelServers servers, IWorkerFeed feed, IStateFetcher fetcher, IWorkPusher pusher, IJournalRelay journals, IImageRelay images, TimeProvider time) : IWorkRunner
{
    private readonly TimeSpan usageEvery = TimeSpan.FromMinutes(1);

    private readonly TimeSpan sendEvery = TimeSpan.FromMinutes(5);

    // The prompts sent to each job under way, and whether its work took them.
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, Task>> sent = new();

    /// <inheritdoc />
    public async Task<bool> Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = "Text engines run on Linux only.", IsUnprompted = true }, cancellation);
            return true;
        }

        sent[job.Id] = new();
        try
        {
            SuiteRef suite = paths.Suite(registrationId, job.SuiteId);
            EngineSpec engine = await accounts.Spec(servers, registrationId, job, cancellation);
            string change = job.SessionKey ?? job.Id;
            Directory.CreateDirectory(suite.Location);
            await pusher.Recover(client, job.Id, suite, change, cancellation);
            SourceManifest manifest = await client.Send(new GetSourceManifest { JobId = job.Id }, cancellation);
            IReadOnlyList<ProductSource> products = await fetcher.Bring(worker, suite, client, job.Id, manifest.Sources, cancellation);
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
                Helpers = await accounts.Helpers(servers, registrationId, job, cancellation),
                HelpsItself = job.HelpsItself,
                Prompt = manifest.Prompt ?? job.Prompt ?? string.Empty,
                Instructions = job.Instructions ?? string.Empty,
                Attachments = attachments,
                History = job.History,
                Missed = job.Missed,
                Record = job.Record,
                Images = job.Images,
                Journals = job.Journals,
                StatusInterval = job.StatusMinutes > 0 ? TimeSpan.FromMinutes(job.StatusMinutes) : null,
                ConfirmsPrompts = job.ConfirmsPrompts,
                Asks = job.Asks,
                Priority = job.Priority,

                // An update or a merge starts from files Dev prepared, and is done anew from them.
                KeepsUnsent = manifest.Prompt is null,
            }, cancellation);

            HelperUses helped = new();
            (WorkerEvent end, IReadOnlyList<UsageWindow> windows) = await FollowSending(client, job.Id, suite, change, helped, cancellation);
            string? pushed = await PushAll(client, job.Id, suite, change, cancellation);
            await SendBack(client, windows, job, pushed, end, helped.Take(), cancellation);
            return !end.IsUnavailable && !helped.IsUnavailable;
        }
        catch (OperationCanceledException)
        {
            await worker.Send(new CancelJob { JobId = job.Id }, CancellationToken.None);
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException)
        {
            // When the computer stops the runner, its worker may go first, which is no failure of the work.
            await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = exception.Message, IsUnprompted = true }, CancellationToken.None);
            return true;
        }
        finally
        {
            sent.TryRemove(job.Id, out _);
            if (Directory.Exists(Attachments(job.Id)))
            {
                Directory.Delete(Attachments(job.Id), true);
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
            await client.Download(jobId, file.Id, path, cancellation);
            fetched.Add(new() { Name = name, Path = path });
        }

        return fetched;
    }

    // Follows the job to its end, sending what it alters on the way.
    private async Task<(WorkerEvent End, IReadOnlyList<UsageWindow> Windows)> FollowSending(IDevClient client, string jobId, SuiteRef suite, string change, HelperUses helped, CancellationToken cancellation)
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        Task sending = SendAltered(client, jobId, suite, change, started.Task, ended.Token, cancellation);
        try
        {
            return await Follow(client, jobId, started, helped, cancellation);
        }
        finally
        {
            await ended.CancelAsync();
            await sending.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    // Reads the worker's events until the job ends, passing on what the AI says on the way.
    private async Task<(WorkerEvent End, IReadOnlyList<UsageWindow> Windows)> Follow(IDevClient client, string jobId, TaskCompletionSource started, HelperUses helped, CancellationToken cancellation)
    {
        long tokens = 0;
        long told = 0;
        DateTimeOffset toldAt = DateTimeOffset.UtcNow;
        IReadOnlyList<UsageWindow> windows = [];
        string? model = null;
        using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        List<Task> asked = [];
        while (true)
        {
            foreach (WorkerEvent item in await feed.Next(jobId, cancellation))
            {
                tokens += item.Tokens;
                windows = item.Windows.Count > 0 ? item.Windows : windows;
                model = item.Model ?? model;
                if (item.HelperUse is { } use)
                {
                    helped.Add(use);
                }

                switch (item.Kind)
                {
                    case WorkerEventKind.Queued when item.Text.Length > 0:
                        await client.Send(new ReportJob { JobId = jobId, Activity = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Started:
                        started.TrySetResult();
                        await client.Send(new ReportJob { JobId = jobId, Activity = "Working", Model = model }, cancellation);
                        break;
                    case WorkerEventKind.Status:
                        await client.Send(new ReportJob { JobId = jobId, Status = item.Text, Model = model, Tokens = tokens - told, Windows = windows, HelperUses = helped.Take() }, cancellation);
                        (told, toldAt) = (tokens, DateTimeOffset.UtcNow);
                        break;
                    case WorkerEventKind.Image when item is { Image: { } image, ImageFolder: { } folder }:
                        asked.Add(images.Pass(client, jobId, image, folder, ended.Token));
                        break;
                    case WorkerEventKind.Journal when item.Journal is { } call:
                        asked.Add(journals.Pass(client, jobId, call, ended.Token));
                        break;
                    case WorkerEventKind.Helper when item.HelperTask is { } task:
                        await client.Send(new ReportJob { JobId = jobId, HelperTask = task }, cancellation);
                        break;
                    case WorkerEventKind.Output:
                        await client.Send(new ReportJob { JobId = jobId, Output = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Completed or WorkerEventKind.Paused or WorkerEventKind.Failed or WorkerEventKind.LimitReached:
                        await ended.CancelAsync();
                        await Task.WhenAll(asked).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                        return (item with { Model = model, Tokens = tokens - told }, windows);
                    default:
                        break;
                }

                // Dev holds work to its engine's limit, so it hears of what is used while the work goes on, and at once of an
                // engine whose helper was refused, which other work may be about to take.
                if (((tokens > told || item.Windows.Count > 0 || helped.HasNews) && DateTimeOffset.UtcNow - toldAt >= usageEvery) || item.HelperUse is { IsLimit: true })
                {
                    await client.Send(new ReportJob { JobId = jobId, Model = model, Tokens = tokens - told, Windows = windows, HelperUses = helped.Take() }, cancellation);
                    (told, toldAt) = (tokens, DateTimeOffset.UtcNow);
                }
            }
        }
    }

    // What was altered is sent now and then, so that little is lost if this computer goes. The first of a job is all since
    // its start, as what an earlier one sent need not have been taken in. One under way when the work ends is finished.
    private async Task SendAltered(IDevClient client, string jobId, SuiteRef suite, string change, Task started, CancellationToken ended, CancellationToken cancellation)
    {
        string? sent = null;
        await started.WaitAsync(ended);
        while (true)
        {
            await Task.Delay(sendEvery, time, ended);
            try
            {
                string? pushed = await pusher.Push(client, jobId, new() { Suite = suite, ChangeId = change, IsUnderWay = true, IsFromStart = sent is null }, cancellation);
                if (pushed is not null && pushed != sent)
                {
                    await client.Send(new ReportJob { JobId = jobId, Pushed = pushed }, cancellation);
                    sent = pushed;
                }
            }
            catch (Exception exception) when (!cancellation.IsCancellationRequested && exception is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
            {
                // The next one, or the end of the work, sends it all again.
            }
        }
    }

    // What cannot be sent now is kept by the worker for the change's next work, but is worth a few tries first.
    private async Task<string?> PushAll(IDevClient client, string jobId, SuiteRef suite, string change, CancellationToken cancellation)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await pusher.Push(client, jobId, new() { Suite = suite, ChangeId = change, IsFromStart = true }, cancellation);
            }
            catch (Exception exception) when (attempt < 3 && exception is IOException or HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError })
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellation);
            }
        }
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

    private async Task SendBack(IDevClient client, IReadOnlyList<UsageWindow> windows, RunnerJob job, string? pushed, WorkerEvent end, IReadOnlyList<HelperUse> helped, CancellationToken cancellation)
    {
        await client.Send(new FinishJob
        {
            JobId = job.Id,
            ResetsAt = end.ResetsAt,
            Joined = await Taken(job.Id),
            Success = end.Kind is WorkerEventKind.Completed or WorkerEventKind.Paused,
            Error = end.Kind is WorkerEventKind.Failed or WorkerEventKind.LimitReached ? end.Text : null,
            Summary = end.Kind == WorkerEventKind.Completed ? end.Text : null,
            Paused = end.Kind is WorkerEventKind.Paused or WorkerEventKind.LimitReached,
            Pushed = pushed,
            Model = end.Model,
            Tokens = end.Tokens,
            Windows = windows,
            HelperUses = helped,
            IsUnprompted = end.IsUnprompted,
            Report = end.Report,
        }, cancellation);
    }
}
