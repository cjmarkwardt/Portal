namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A release build: the check, also of what a runner's AI altered to make it pass, and publishing.
/// </summary>
/// <param name="sandbox">Isolates it.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="jobFiles">Puts files in place.</param>
/// <param name="reader">Finds the check and publish scripts.</param>
internal sealed class BuildJob(ISandbox sandbox, IRepositoryStore repositories, IJobFiles jobFiles, IActionsReader reader) : IJobRunner
{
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

        if (job.Commit is null)
        {
            // What a runner altered to make the check pass is checked before the line moves to it.
            string target = job.Fixed ?? commit;

            if (actions.Check is { } check)
            {
                Print(context, job, "Checking.\n");
                (CommandResult result, _) = await jobFiles.Run(Action(context, job, space, check, "check") with { ChangeId = job.Fixed is null ? null : job.FixChangeId }, target, uses, null, cancellation);
                await context.Flush();

                if (!result.IsSuccess)
                {
                    return context.End(WorkerEventKind.Finished, Masked(job, result.Tail)) with { Success = false, Commit = target, IsFixable = true };
                }
            }

            if (job.Fixed is not null)
            {
                if ((await reader.Read(space, job.ProductId, target, cancellation)).Problem is { } broken)
                {
                    return Failed(context, $"The fix left actions.json unreadable. {broken}", target);
                }

                if (!await repositories.Advance(space, job.ProductId, job.LineId, target, job.Head ?? commit, cancellation))
                {
                    return Failed(context, "The line changed while it was checked. Make the release again.", target);
                }

                // What was fixed can be shown as a change under the job's identifier.
                await repositories.Mark(space, job.ProductId, job.JobId, target, cancellation);
                await context.Report(WorkerEventKind.Fixed, job.Said, target);
            }

            commit = target;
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

        return context.End(WorkerEventKind.Finished) with { Success = true, Files = files, Commit = commit };
    }

    private WorkerEvent Failed(IJobContext context, string reason, string commit)
        => context.End(WorkerEventKind.Finished, reason) with { Success = false, Commit = commit };

    private string Masked(BuildRelease job, string text)
        => text.Masked(job.Secrets ?? new Dictionary<string, string>());

    private void Print(IJobContext context, BuildRelease job, string text)
        => context.Output(Masked(job, text));

    private string FolderOf(BuildRelease job)
        => (job.ProductFolder.Length > 0 ? job.ProductFolder : job.ProductName).AsName();

    private ActionRun Action(IJobContext context, BuildRelease job, SuiteSpace space, string script, string step)
        => new()
        {
            Space = space,
            JobId = job.JobId,
            ProductId = job.ProductId,
            Name = FolderOf(job),
            Folder = space.Build($"{job.JobId}-{step}"),
            Output = space.Build($"{job.JobId}-{step}-output"),
            Script = script,
            Version = job.Version,
            IsRebuild = job.Commit is not null,
            Secrets = job.Secrets ?? new Dictionary<string, string>(),
            Written = context.Output,
            LineId = job.LineId
        };
}
