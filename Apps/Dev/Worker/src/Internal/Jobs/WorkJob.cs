namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// AI work on a change.
/// </summary>
/// <param name="sandbox">Isolates the work.</param>
/// <param name="copies">The copies of changes.</param>
/// <param name="jobFiles">Puts files in place.</param>
/// <param name="engine">The AI.</param>
/// <param name="journals">Passes on what the AI asks of journals.</param>
internal sealed class WorkJob(ISandbox sandbox, ICopyStore copies, IJobFiles jobFiles, IEngine engine, IJournalDesk journals) : IJobRunner
{
    /// <inheritdoc />
    public async Task<WorkerEvent> Run(IJobContext context, CancellationToken cancellation = default)
    {
        StartJob job = context.Record.Work!;
        using CancellationTokenSource preparing = CancellationTokenSource.CreateLinkedTokenSource(cancellation, context.Halted);

        try
        {
            return await Work(context, job, preparing.Token, cancellation);
        }
        catch (Exception) when (context.Halted.IsCancellationRequested && !cancellation.IsCancellationRequested)
        {
            return context.End(WorkerEventKind.Paused);
        }
    }

    private async Task<WorkerEvent> Work(IJobContext context, StartJob job, CancellationToken preparing, CancellationToken cancellation = default)
    {
        // A virtual machine being started is left to finish starting; the job only stops waiting for it.
        SuiteSpace space = await sandbox.Open(job.Suite, cancellation).WaitAsync(preparing);
        ChangeCopy copy = await copies.Ensure(space, job.ChangeId, job.Product, job.KeepsUnsent, preparing);
        using IUsedFolders used = await jobFiles.Uses(space, job.JobId, job.Uses, preparing);
        string prompt = await jobFiles.Attach(space, copy, job.Attachments, job.Prompt, preparing);
        IReadOnlyList<string> notes = job.Record is { Length: > 0 } record ? [await jobFiles.History(space, copy, record, preparing)] : [];
        await using IWorkEnvironment environment = await sandbox.Enter(new EnvironmentSpec { Space = space, Copy = copy, Uses = used.Folders }, preparing);
        EngineTask task = new()
        {
            Kind = EngineTaskKind.Work,
            ChangeId = job.ChangeId,
            Engine = job.Engine,
            Helpers = job.Helpers,
            HelpsItself = job.HelpsItself,
            Environment = environment,
            Instructions = jobFiles.Instructions(job.Instructions, copy.Name, used.Folders, environment),
            History = job.History,
            Missed = job.Missed,
            Notes = notes,
            Asks = job.Asks,
            Images = job.Images,
            Journals = new(journals, job.JobId, job.Journals),
            StatusInterval = job.StatusInterval,
            ConfirmsPrompts = job.ConfirmsPrompts,
        };

        EngineOutcome outcome;

        await using (IEngineSession session = await engine.Open(task, context, preparing))
        {
            if (context.Pausing is not null)
            {
                return context.End(WorkerEventKind.Paused);
            }

            List<JobAttachment> attachments = [.. job.Attachments];

            foreach (SendToJob early in await context.Attach(session, cancellation))
            {
                prompt = $"{prompt}\n\n{early.Text}";
                attachments.AddRange(early.Attachments);
            }

            outcome = await session.Run(prompt, attachments, cancellation);
            context.Detach();
        }

        if (outcome.Kind != EngineOutcomeKind.Completed)
        {
            return context.End(outcome);
        }

        string title = job.Title.Length > 0 ? job.Title : job.Prompt.Split('\n')[0];
        CheckpointResult checkpoint = await copies.Checkpoint(space, copy, title, job.Credits, cancellation);
        return context.End(outcome) with { Commit = checkpoint.Commit, HasChanges = checkpoint.HasChanges };
    }
}
