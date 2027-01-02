namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// The rig's own runner: it takes the work of the suite's engine as soon as a request queues it, answers what it is
/// asked and reports what a test tells it to.
/// </summary>
internal sealed class RigRunner(Rig rig)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly ConcurrentQueue<WorkerEvent> waiting = new();
    private readonly ConcurrentDictionary<string, CheckpointResult> results = new();
    private readonly ConcurrentQueue<string> summarizing = new();
    private long number;

    /// <summary>What it says at once is new in a release, or null to leave that waiting like other work.</summary>
    public string? Summary { get; set; } = "Better.";

    public string Id { get; set; } = "";

    /// <summary>Whether it is switched off.</summary>
    public bool IsAway { get; set; }

    /// <summary>Whether it is there but takes nothing, so that work waits for it.</summary>
    public bool IsHolding { get; set; }

    /// <summary>Whether it leaves questions unanswered.</summary>
    public bool IsSilent { get; set; }

    /// <summary>Whether its work no longer takes the prompts sent to it.</summary>
    public bool IsRefusing { get; set; }

    /// <summary>Every piece of work and question job it was given, in order.</summary>
    public List<RigJob> Jobs { get; } = [];

    /// <summary>The release scripts it was given to run, in order.</summary>
    public List<RunnerJob> Scripts { get; } = [];

    /// <summary>Everything else it was told, in order.</summary>
    public List<RunnerJob> Controls { get; } = [];

    /// <summary>The questions it was asked, in order.</summary>
    public List<RunnerQuery> Asked { get; } = [];

    /// <summary>What it answers each kind of question with.</summary>
    public Dictionary<RunnerQueryKind, Func<RunnerQuery, ReportAnswer>> Answers { get; } = new()
    {
        [RunnerQueryKind.Models] = query => new() { QueryId = query.Id, Models = new() { Models = [new() { Name = "sonnet", Efforts = ["low", "medium", "high"] }] } },
        [RunnerQueryKind.Account] = query => new() { QueryId = query.Id, Account = new() { Provider = query.Provider, IsInstalled = true, IsSignedIn = true } },
    };

    public IEnumerable<RunnerJob> Sent => Controls.Where(job => job.Kind == RunnerJobKind.Send);

    public IEnumerable<(string JobId, bool Hard)> Pauses => Controls.Where(job => job.Kind is RunnerJobKind.Pause or RunnerJobKind.Stop)
        .Select(job => (job.TargetJobId!, job.Kind == RunnerJobKind.Stop));

    public IEnumerable<string> Cancels => Controls.Where(job => job.Kind == RunnerJobKind.Cancel).Select(job => job.TargetJobId!);

    /// <summary>The questions put to the AI, as opposed to those about engines.</summary>
    public IReadOnlyList<RunnerQuery> Questions => [.. Asked.Where(query => query.Kind == RunnerQueryKind.Ask)];

    public void Answer(RunnerQuery query, ReportAnswer answer)
        => rig.Get<IRunnerAsks>().Answer(Id, answer with { QueryId = query.Id });

    /// <summary>Takes what is queued for it and answers what it is asked.</summary>
    public async Task Take()
    {
        if (Id.Length == 0 || IsAway)
        {
            return;
        }

        if (IsHolding)
        {
            rig.Get<IRunnerLink>().Heard(Id);
            return;
        }

        await gate.WaitAsync();
        try
        {
            // Asked through the store, which may not have loaded yet after a restart.
            while (await rig.Store.Run(() => rig.Store.Global.Runners.Find(Id) is { IsRemoved: false }))
            {
                string[] active = await rig.Store.Run(() => rig.Store.Suites.SelectMany(suite => suite.Jobs).Where(job => job.ComputerId == Id && job.Delivered is not null).Select(job => job.Id).ToArray());
                RunnerJobs found = await rig.Get<IRunnerService>().Poll(Id, Rig.AppUrl, new() { Version = rig.RunnerVersion, IsIsolationReady = true, ActiveJobIds = active, Engines = -1 });
                foreach (RunnerQuery query in found.Queries)
                {
                    Asked.Add(query);
                    if (!IsSilent)
                    {
                        Answer(query, Answers.TryGetValue(query.Kind, out Func<RunnerQuery, ReportAnswer>? answer) ? answer(query) : new() { QueryId = query.Id });
                    }
                }

                foreach (RunnerJob job in found.Jobs)
                {
                    await Accept(job);
                }

                if (found.Jobs.Count == 0 && found.Queries.Count == 0)
                {
                    break;
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Reports the release summaries it was asked for, which take no time.</summary>
    public async Task Summarize()
    {
        while (summarizing.TryDequeue(out string? jobId))
        {
            await Report(new() { Number = ++number, JobId = jobId, Kind = WorkerEventKind.Completed, Text = JsonSerializer.Serialize(new ReleaseHighlights { Highlights = [Summary ?? ""] }, DevJson.Options) });
            await Take();
        }
    }

    /// <summary>Keeps an event of one of its jobs, to be reported by the next pump.</summary>
    public bool Keep(WorkerEvent item)
    {
        if (Jobs.All(job => job.JobId != item.JobId))
        {
            return false;
        }

        waiting.Enqueue(item with { Number = ++number });
        return true;
    }

    /// <summary>Reports the events kept, as a runner does of its worker's.</summary>
    public async Task Report()
    {
        while (waiting.TryDequeue(out WorkerEvent? item))
        {
            await Report(item);
            await Take();
        }
    }

    /// <summary>What the worker makes of the work a job sent back.</summary>
    public CheckpointResult? Result(ApplyWork work)
        => work.Commit?.StartsWith("sent-", StringComparison.Ordinal) == true ? results.GetValueOrDefault(work.Commit["sent-".Length..]) : null;

    private async Task Accept(RunnerJob job)
    {
        if (job.Kind == RunnerJobKind.Script)
        {
            Scripts.Add(job);
            return;
        }

        if (job.Kind is not (RunnerJobKind.Work or RunnerJobKind.Ask or RunnerJobKind.Chat))
        {
            Controls.Add(job);
            return;
        }

        JobData data = await rig.Store.Run(() => rig.Store.Suite(job.SuiteId)!.Jobs.Find(job.Id)! with { });
        SourceManifest? manifest = job.Kind is RunnerJobKind.Work or RunnerJobKind.Chat ? await rig.Get<IRunnerService>().Manifest(Id, job.Id) : null;
        Jobs.Add(new()
        {
            JobId = job.Id,
            Kind = data.Kind,
            ChangeId = data.ChangeId,
            ReleaseId = data.ReleaseId,
            CycleId = data.CycleId,
            ChatId = data.ChatId,
            Prompt = manifest?.Prompt ?? job.Prompt ?? "",
            Instructions = job.Instructions ?? "",
            Engine = new(job.EngineId!, job.Model, job.Effort),
            Continue = data.Continue,
            MayReject = data.MayReject,
            History = job.History,
            Missed = job.Missed,
            Record = job.Record,
            Handed = job,
        });
        if (data.Kind == JobKind.Highlights && Summary is not null)
        {
            summarizing.Enqueue(job.Id);
        }
    }

    private async Task Report(WorkerEvent item)
    {
        IRunnerService runners = rig.Get<IRunnerService>();
        switch (item.Kind)
        {
            case WorkerEventKind.Queued or WorkerEventKind.Started:
                await runners.Report(Id, new() { JobId = item.JobId, Activity = item.Text.Length > 0 ? item.Text : "Working" });
                return;
            case WorkerEventKind.Status:
                await runners.Report(Id, new() { JobId = item.JobId, Status = item.Text });
                return;
            case WorkerEventKind.Completed or WorkerEventKind.Paused or WorkerEventKind.Failed or WorkerEventKind.LimitReached:
                break;
            default:
                throw new InvalidOperationException($"A runner reports no {item.Kind} event.");
        }

        // What a worker would keep of work that did not complete is what the change had.
        bool hasFiles = await rig.Store.Run(() => rig.Store.Suites.SelectMany(suite => suite.Changes)
            .FirstOrDefault(change => Jobs.Any(job => job.JobId == item.JobId && job.ChangeId == change.Id))?.HasFiles == true);
        results[item.JobId] = new() { Commit = item.Commit, HasChanges = item.Kind == WorkerEventKind.Completed ? item.HasChanges : item.HasChanges || hasFiles };
        string[] sent = [.. Sent.Where(job => job.TargetJobId == item.JobId).Select(job => job.Id)];
        bool isLimit = item.Kind == WorkerEventKind.LimitReached;
        string? pushed = Jobs.Last(job => job.JobId == item.JobId).Kind is JobKind.Work or JobKind.Update or JobKind.Merge or JobKind.Fix ? $"sent-{item.JobId}" : null;
        if (pushed is not null)
        {
            await runners.Pushed(Id, item.JobId, pushed, await runners.Push(Id, item.JobId, pushed, "pack"));
        }

        await runners.Finish(Id, new()
        {
            JobId = item.JobId,
            Success = item.Kind is WorkerEventKind.Completed or WorkerEventKind.Paused,
            Summary = item.Kind == WorkerEventKind.Completed ? item.Text : null,
            Error = isLimit ? "The usage limit." : item.Kind == WorkerEventKind.Failed ? item.Text : null,
            Paused = item.Kind == WorkerEventKind.Paused || isLimit,
            Pushed = pushed,
            ResetsAt = item.ResetsAt,
            Joined = IsRefusing ? [] : sent,
            IsUnprompted = item.IsUnprompted,
            Report = item.Report ?? (item.Kind == WorkerEventKind.Completed ? new() : null),
            Model = item.Model,
            Tokens = item.Tokens,
            Windows = item.Windows,
        });
    }
}
