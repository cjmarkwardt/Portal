namespace Markwardt.Portal.Dev;

/// <summary>
/// What making and deploying a release share: the runs of its scripts on runners, what those are given, and what the AI
/// fixes on the way; only within <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IReleaseScripts
{
    /// <summary>The folder a release's files are in.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="releaseId">The release.</param>
    /// <returns>The folder.</returns>
    string Folder(SuiteState suite, string releaseId);

    /// <summary>Has a runner behind the Release job's agent run a script of a release, which takes no AI.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="step">The script.</param>
    /// <returns>Whether one took it on; otherwise it waits for one.</returns>
    bool Start(SuiteState suite, ReleaseData release, ReleaseStep step);

    /// <summary>Has the Release job's agent fix what failed.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="prompt">What to fix.</param>
    /// <returns>Whether an engine took it on; otherwise it waits for one.</returns>
    bool Fix(SuiteState suite, ReleaseData release, string prompt);

    /// <summary>Gives a job of a release to a runner.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="job">The job.</param>
    void Submit(SuiteState suite, ReleaseData release, JobData job);

    /// <summary>Why a release waits for a runner.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="isScript">Whether it waits to run a script, rather than for the AI.</param>
    /// <returns>The reason, or null when a runner has its work.</returns>
    string? Waiting(SuiteState suite, ReleaseData release, bool isScript);

    /// <summary>A script's job as a runner gets it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <returns>The job.</returns>
    RunnerJob ForRunner(SuiteState suite, JobData job);

    /// <summary>The release files a script's runner is given.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <returns>The files.</returns>
    IReadOnlyList<ReleaseSource> Files(SuiteState suite, JobData job);

    /// <summary>Records a run of a script.</summary>
    /// <param name="release">The release.</param>
    /// <param name="job">Its job.</param>
    /// <param name="isSuccess">Whether it succeeded.</param>
    void Record(ReleaseData release, JobData job, bool isSuccess);

    /// <summary>Records what the AI fixed, now on the line, as a change.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <returns>The change.</returns>
    ChangeData Landed(SuiteState suite, ReleaseData release);

    /// <summary>Lets go of what is kept of a fix.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void DropFix(SuiteState suite, ReleaseData release);

    /// <summary>Adds to what a release's page shows was printed.</summary>
    /// <param name="release">The release.</param>
    /// <param name="text">The text.</param>
    void Print(ReleaseData release, string text);

    /// <summary>
    /// Does something that asks the worker, once the change under way is saved. It is not done twice at once, and what
    /// finds the worker away is left to be asked again.
    /// </summary>
    /// <param name="key">What it is, so that it is under way once.</param>
    /// <param name="work">The work, which takes the state itself.</param>
    void Later(string key, Func<CancellationToken, Task> work);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="briefs">What the AI is given.</param>
/// <param name="jobs">The jobs.</param>
/// <param name="agents">Who does them.</param>
/// <param name="dependencies">What changes wait on.</param>
/// <param name="behind">Keeps what changes lack of their lines.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">Reports failures.</param>
internal sealed class ReleaseScripts(IStore store, IOutbox outbox, IBriefs briefs, IJobs jobs, IAgents agents, IDependencies dependencies, IBehind behind, TimeProvider time, ILogger<ReleaseScripts> logger) : IReleaseScripts
{
    private readonly int outputLimit = 200_000;

    // The built files a Deploy is given are all of its folder.
    private readonly string deployFolder = "files";

    // A worker that is slow to answer holds nobody up.
    private readonly TimeSpan patience = TimeSpan.FromMilliseconds(500);

    private readonly ConcurrentDictionary<string, bool> underway = new();

    /// <inheritdoc />
    public string Folder(SuiteState suite, string releaseId)
        => Path.Combine(suite.Location, "releases", releaseId);

    /// <inheritdoc />
    public bool Start(SuiteState suite, ReleaseData release, ReleaseStep step)
    {
        if (Choose(suite, release, true) is not { } choice)
        {
            return false;
        }

        JobData job = jobs.Create(JobKind.Script, choice);
        job.Step = step;
        Print(release, $"{step}\n");
        Submit(suite, release, job);
        return true;
    }

    /// <inheritdoc />
    public bool Fix(SuiteState suite, ReleaseData release, string prompt)
    {
        if (Choose(suite, release, false) is not { } choice)
        {
            return false;
        }

        ProductData product = suite.Products.Find(release.ProductId)!;
        LineData line = suite.Lines.Find(release.LineId)!;
        string guide = briefs.Guide(suite, product, InstructionKind.Release);
        JobData job = jobs.Create(JobKind.Fix, choice);
        job.Instructions = guide.Length > 0 ? $"{briefs.Instructions(suite, line)}\n\n## Instructions for releasing\n{guide}" : briefs.Instructions(suite, line);
        job.Prompt = prompt;
        Submit(suite, release, job);
        return true;
    }

    /// <inheritdoc />
    public void Submit(SuiteState suite, ReleaseData release, JobData job)
    {
        job.ReleaseId = release.Id;
        job.UserId = release.RunUserId;
        release.JobId = job.Id;
        jobs.Submit(suite, job);
    }

    /// <inheritdoc />
    public string? Waiting(SuiteState suite, ReleaseData release, bool isScript)
    {
        if (suite.Jobs.Find(release.JobId) is { } job)
        {
            return job.Delivered is null ? $"Waiting for {store.Global.Runners.Find(job.ComputerId)?.Name ?? "a runner"}." : null;
        }

        ProductData product = suite.Products.Find(release.ProductId)!;
        AgentPick? pick = agents.Job(suite, SuiteJobKind.Release, product).SelectMany(group => group).FirstOrDefault();
        return agents.Why(suite, pick, Use(suite, release, isScript));
    }

    /// <inheritdoc />
    public RunnerJob ForRunner(SuiteState suite, JobData job)
    {
        ReleaseData release = suite.Releases.Find(job.ReleaseId)!;
        ProductData product = suite.Products.Find(release.ProductId)!;
        ReleaseStep step = job.Step!.Value;
        bool isDeploy = step == ReleaseStep.Deploy;
        string folder = isDeploy ? deployFolder : product.FolderName;
        return new()
        {
            Id = job.Id,
            Kind = RunnerJobKind.Script,
            SuiteId = suite.Id,
            ProductId = product.Id,
            ProductFolder = folder,
            Version = release.Version,
            CopyKey = $"release-{release.Id}",
            Step = step,
            Folders = isDeploy ? [folder] : [folder, .. Used(suite, release).Select(used => suite.Products.Find(used.ProductId)!.FolderName)],
            Script = step switch
            {
                ReleaseStep.Check => release.CheckScript,
                ReleaseStep.Build => release.BuildScript,
                _ => release.DeployScript,
            },
            ScriptContent = isDeploy ? release.DeployText : null,

            // Only the approved Deploy of a release is given secrets.
            Environment = isDeploy ? product.Secrets.Where(secret => secret.Value.Length > 0).ToDictionary(secret => secret.Name, secret => secret.Value) : null,
            Attachments = [.. Files(suite, job).Select(file => new RunnerAttachment { Id = file.Sha256, Name = file.Name })],

            // What was fixed but is not on the line yet shares nothing with what is.
            UnmergedId = !isDeploy && release.FixCommit is not null ? $"fix-{release.Id}" : null,
            IsClean = true,
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<ReleaseSource> Files(SuiteState suite, JobData job)
    {
        if (suite.Releases.Find(job.ReleaseId) is not { } release)
        {
            return [];
        }

        IEnumerable<ReleaseSource> Of(ReleaseData of, string folder)
            => of.Files.Select(file => new ReleaseSource($"{folder}/{file.Name}", file.Sha256, Path.Combine(Folder(suite, of.Id), file.Name)));

        return job.Step == ReleaseStep.Deploy
            ? [.. Of(release, deployFolder)]
            : [.. Used(suite, release).SelectMany(used => Of(used, suite.Products.Find(used.ProductId)!.FolderName))];
    }

    /// <inheritdoc />
    public void Record(ReleaseData release, JobData job, bool isSuccess)
        => release.Runs.Add(new()
        {
            Step = job.Step!.Value,
            UserId = job.UserId,
            Commit = (job.Step == ReleaseStep.Deploy ? release.DeployCommit : release.StepCommit) ?? "",
            Time = time.GetUtcNow(),
            IsSuccess = isSuccess,
        });

    /// <inheritdoc />
    public ChangeData Landed(SuiteState suite, ReleaseData release)
    {
        DateTimeOffset now = time.GetUtcNow();
        string said = string.Join("\n\n", release.Said);
        string title = said.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Fixes for a release";
        ChangeData change = new()
        {
            // The worker keeps what was fixed under this ID, so the change's diff is found by it.
            Id = release.FixId!,
            Number = ++suite.Products.Find(release.ProductId)!.NextNumber,
            ProductId = release.ProductId,
            LineId = release.LineId,
            Title = title.Length <= 100 ? title : title[..100],
            Report = said,
            ReporterId = release.RunUserId,
            State = ChangeState.Merged,
            Created = now,
            Updated = now,
            Merged = now,
            Commit = release.FixCommit,
            WorkedOn = true,
            HasCopy = true,
            HasFiles = true,
            CreditIds = [release.RunUserId],
            Thread = [new() { Id = Ids.New(), Kind = ThreadEntryKind.Summary, Text = said, Time = now }],
        };
        suite.Changes.Add(change);
        dependencies.Landed(suite, change);
        behind.Count(suite, release.LineId);
        return change;
    }

    /// <inheritdoc />
    public void DropFix(SuiteState suite, ReleaseData release)
    {
        if (release.FixHead is null && release.RunnerIds.Count == 0)
        {
            return;
        }

        outbox.Add(new DeleteCopy { Suite = suite.Ref, ChangeId = $"fix-{release.Id}" });
        jobs.Drop(suite, release);
        release.RunnerIds.Clear();
        release.FixHead = release.FixCommit = null;
    }

    /// <inheritdoc />
    public void Print(ReleaseData release, string text)
    {
        if (release.Output.Length < outputLimit)
        {
            release.Output += text;
        }
    }

    /// <inheritdoc />
    public void Later(string key, Func<CancellationToken, Task> work)
        => store.Defer(cancellation => Task.WhenAny(Attempt(key, work), Task.Delay(patience, cancellation)));

    private async Task Attempt(string key, Func<CancellationToken, Task> work)
    {
        if (!underway.TryAdd(key, true))
        {
            return;
        }

        try
        {
            await work(CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Work on the release {Key} waits for the worker.", key);
        }
        finally
        {
            underway.TryRemove(key, out _);
        }
    }

    private AgentUse Use(SuiteState suite, ReleaseData release, bool isScript)
        => new() { Product = suite.Products.Find(release.ProductId), Line = suite.Lines.Find(release.LineId), IsScript = isScript };

    private Assignment? Choose(SuiteState suite, ReleaseData release, bool isScript)
        => agents.Choose(suite, agents.Job(suite, SuiteJobKind.Release, suite.Products.Find(release.ProductId)), Use(suite, release, isScript), $"job/{SuiteJobKind.Release}");

    private IEnumerable<ReleaseData> Used(SuiteState suite, ReleaseData release)
        => release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>();
}
