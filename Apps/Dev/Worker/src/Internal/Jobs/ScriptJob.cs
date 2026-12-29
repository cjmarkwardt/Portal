namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A custom action, run in a fresh isolated environment.
/// </summary>
/// <param name="sandbox">Isolates it.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="jobFiles">Puts files in place.</param>
internal sealed class ScriptJob(ISandbox sandbox, IRepositoryStore repositories, IJobFiles jobFiles) : IJobRunner
{
    /// <inheritdoc />
    public async Task<WorkerEvent> Run(IJobContext context, CancellationToken cancellation = default)
    {
        RunScript job = context.Record.Script!;
        SuiteSpace space = await sandbox.Open(job.Suite, cancellation);
        string commit = await repositories.Resolve(space, job.Tree, cancellation);
        IReadOnlyList<UsedFolder> uses = await jobFiles.Uses(space, job.JobId, job.Uses, cancellation);
        IReadOnlyDictionary<string, string> secrets = job.Secrets ?? new Dictionary<string, string>();
        ActionRun run = new()
        {
            Space = space,
            JobId = job.JobId,
            ProductId = job.Product.ProductId,
            Name = job.Product.Name.AsName(),
            Folder = space.Build(job.JobId),
            Output = space.Build($"{job.JobId}-output"),
            Script = job.Script,
            Version = job.Version ?? "",
            Secrets = secrets,
            Written = context.Output,
            ChangeId = job.Tree.ChangeId,
            LineId = job.Product.LineId,
            Step = step => _ = context.Report(WorkerEventKind.Step, step)
        };
        (CommandResult result, IReadOnlyList<WorkerFile> files) = await jobFiles.Run(run, commit, uses, job.OutputFolder, cancellation);
        await context.Flush();
        string problem = result.IsSuccess ? "" : $"The script ended with exit code {result.ExitCode}.\n{result.Tail.Masked(secrets)}";
        return context.End(WorkerEventKind.Finished, problem) with { Success = result.IsSuccess, Files = files, Commit = commit };
    }
}
