namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A release build: the check, the AI fixing what it finds, publishing and the highlights.
/// </summary>
/// <param name="sandbox">Isolates it.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="copies">The copies the AI fixes in.</param>
/// <param name="jobFiles">Puts files in place.</param>
/// <param name="engine">The AI.</param>
/// <param name="events">Keeps events.</param>
/// <param name="reader">Finds the check and publish scripts.</param>
internal sealed class BuildJob(ISandbox sandbox, IRepositoryStore repositories, ICopyStore copies, IJobFiles jobFiles, IEngine engine, IEventLog events, IActionsReader reader) : IJobRunner
{
    private readonly int fixes = 3;

    /// <inheritdoc />
    public async Task<WorkerEvent> Run(IJobContext context, CancellationToken cancellation = default)
    {
        BuildRelease job = context.Record.Build!;
        SuiteSpace space = await sandbox.Open(job.Suite, cancellation);
        string commit = job.Commit ?? await repositories.Head(space, job.ProductId, job.LineId, cancellation);
        IReadOnlyList<UsedFolder> uses = await jobFiles.Uses(space, job.JobId, job.Uses, cancellation);

        ActionsFile actions = await reader.Read(space, job.ProductId, commit, cancellation);

        if (actions.Problem is { } wrong)
        {
            // A release must not go out unchecked because what says how to check it cannot be read.
            return Failed(context, $"actions.json: {wrong}", commit);
        }

        if (job.Commit is null && actions.Check is { } check)
        {
            (string? checkedCommit, WorkerEvent? stopped) = await Check(context, job, space, check, commit, uses, cancellation);

            if (stopped is not null)
            {
                return stopped;
            }

            commit = checkedCommit!;
            actions = await reader.Read(space, job.ProductId, commit, cancellation);
        }

        IReadOnlyList<WorkerFile> files = [];

        if (actions.Publish is { } publish)
        {
            Print(context, job, "Publishing.\n");
            (CommandResult result, files) = await jobFiles.Run(Action(context, job, space, publish, "publish"), commit, uses, job.OutputFolder, cancellation);
            await context.Flush();

            if (!result.IsSuccess)
            {
                return Failed(context, $"Publishing failed with exit code {result.ExitCode}.\n{Masked(job, result.Tail)}", commit);
            }
        }

        if (job.Commit is null && job.ChangeTitles.Count > 0)
        {
            await context.Report(WorkerEventKind.Highlights, await Highlights(context, job, cancellation));
        }

        return context.End(WorkerEventKind.Finished) with { Success = true, Files = files, Commit = commit };
    }

    private WorkerEvent Failed(IJobContext context, string reason, string commit)
        => context.End(WorkerEventKind.Finished, reason) with { Success = false, Commit = commit };

    private string Masked(BuildRelease job, string text)
        => text.Masked(job.Secrets ?? new Dictionary<string, string>());

    private void Print(IJobContext context, BuildRelease job, string text)
        => context.Output(Masked(job, text));

    private ActionRun Action(IJobContext context, BuildRelease job, SuiteSpace space, string script, string step)
        => new()
        {
            Space = space,
            JobId = job.JobId,
            ProductId = job.ProductId,
            Name = job.ProductName.AsName(),
            Folder = space.Build($"{job.JobId}-{step}"),
            Output = space.Build($"{job.JobId}-{step}-output"),
            Script = script,
            // A rolling line is named after its product, a maintained one by its first two numbers.
            LineName = job.Version.Split('.') is [string first, string second, _] && int.TryParse(first, CultureInfo.InvariantCulture, out int major) && major < 1000 ? $"{first}.{second}" : job.ProductName,
            Version = job.Version,
            IsRebuild = job.Commit is not null,
            Secrets = job.Secrets ?? new Dictionary<string, string>(),
            Written = context.Output
        };

    // The line moves only once what the AI fixed passes the check.
    private async Task<(string? Commit, WorkerEvent? Stopped)> Check(IJobContext context, BuildRelease job, SuiteSpace space, string script, string head, IReadOnlyList<UsedFolder> uses, CancellationToken cancellation)
    {
        string fixing = $"fix-{job.JobId}";
        string current = head;
        List<string> said = [];
        IWorkEnvironment? environment = null;
        IEngineSession? session = null;

        try
        {
            for (int attempt = 0; ; attempt++)
            {
                Print(context, job, "Checking.\n");
                (CommandResult result, _) = await jobFiles.Run(Action(context, job, space, script, "check"), current, uses, null, cancellation);
                await context.Flush();

                if (result.IsSuccess)
                {
                    break;
                }

                string problem = Masked(job, result.Tail);

                if (job.Engine is null || attempt >= fixes)
                {
                    return (null, Failed(context, $"The check failed.\n{problem}", current));
                }

                await context.Report(WorkerEventKind.Status, "The check failed; the AI is fixing it.");
                ChangeCopy copy = await copies.Ensure(space, fixing, new ProductSource { ProductId = job.ProductId, Name = job.ProductName, LineId = job.LineId }, cancellation);

                if (session is null)
                {
                    environment = await sandbox.Enter(new EnvironmentSpec { Space = space, Copy = copy, Uses = uses }, cancellation);
                    session = await engine.Open(new EngineTask { Kind = EngineTaskKind.Fix, ChangeId = fixing, Engine = job.Engine, Environment = environment, Product = copy.Name, Instructions = jobFiles.Instructions(job.Instructions, copy.Name, uses, environment) }, context, cancellation);
                }

                string prompt = $"Before version {job.Version} of {job.ProductName} is released, its check, `{script}`, must pass, and it failed. Find out why and fix it in {copy.Name}/. Do not weaken the check unless the check itself is wrong. The end of its output:\n\n{problem}";
                EngineOutcome outcome = await session.Run(prompt, [], cancellation);

                if (outcome.Kind == EngineOutcomeKind.LimitReached)
                {
                    await context.Report(WorkerEventKind.LimitReached, outcome.Text);
                    return (null, Failed(context, "The engine reached its usage limit.", current));
                }

                if (outcome.Kind != EngineOutcomeKind.Completed)
                {
                    return (null, Failed(context, $"The check failed and the AI could not fix it. {outcome.Text}\n{problem}", current));
                }

                CheckpointResult checkpoint = await copies.Checkpoint(space, copy, $"Fix before release {job.Version}", job.Credits, cancellation);

                if (checkpoint.Commit == current)
                {
                    return (null, Failed(context, $"The check failed and the AI altered nothing.\n{problem}", current));
                }

                current = checkpoint.Commit!;
                said.Add(outcome.Text);
            }

            if (current != head)
            {
                if ((await reader.Read(space, job.ProductId, current, cancellation)).Problem is { } broken)
                {
                    return (null, Failed(context, $"The fix left actions.json unreadable. {broken}", current));
                }

                if (!await repositories.Advance(space, job.ProductId, job.LineId, current, head, cancellation))
                {
                    return (null, Failed(context, "The line changed while it was checked. Make the release again.", current));
                }

                // What was fixed can be shown as a change under the job's identifier.
                await repositories.Mark(space, job.ProductId, job.JobId, current, cancellation);
                await context.Report(WorkerEventKind.Fixed, string.Join("\n\n", said), current);
            }

            return (current, null);
        }
        finally
        {
            if (session is not null)
            {
                await session.DisposeAsync();
            }

            if (environment is not null)
            {
                await environment.DisposeAsync();
                await copies.Delete(space, fixing, CancellationToken.None);
                await sandbox.Remove(space, fixing, CancellationToken.None);
                await engine.Forget(fixing, CancellationToken.None);
            }
        }
    }

    private async Task<string> Highlights(IJobContext context, BuildRelease job, CancellationToken cancellation)
    {
        string titles = string.Join('\n', job.ChangeTitles.Select(title => $"- {title}"));

        if (job.Engine is null)
        {
            return titles;
        }

        try
        {
            await using IEngineSession session = await engine.Open(new EngineTask { Kind = EngineTaskKind.Highlights, ChangeId = $"highlights-{job.JobId}", Engine = job.Engine }, context, cancellation);
            EngineOutcome outcome = await session.Run($"Write a short high-level bulleted summary, for its users, of what is new in this release of {job.ProductName}, from the titles of its changes. Reply with the bullets only, each line starting with \"- \".\n\n{titles}", [], cancellation);
            return outcome.Kind == EngineOutcomeKind.Completed && outcome.Text.Length > 0 ? outcome.Text : titles;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A release is not lost for want of a summary.
            await events.Add(context.End(WorkerEventKind.Output, $"The summary could not be written: {exception.Message}\n"));
            return titles;
        }
    }
}
