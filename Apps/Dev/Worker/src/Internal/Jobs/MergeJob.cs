namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Merges a change into its line: the line into the change's copy, the AI checking and resolving, and then the line
/// moved to the result. An update stops short of that: the result stays the change's own. Nothing lands when it fails.
/// </summary>
/// <param name="sandbox">Isolates the work.</param>
/// <param name="copies">The copies of changes.</param>
/// <param name="jobFiles">Puts files in place.</param>
/// <param name="engine">The AI.</param>
internal sealed class MergeJob(ISandbox sandbox, ICopyStore copies, IJobFiles jobFiles, IEngine engine) : IJobRunner
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> queues = new();

    private readonly int tries = 3;

    /// <inheritdoc />
    public async Task<WorkerEvent> Run(IJobContext context, CancellationToken cancellation = default)
    {
        StartJob job = context.Record.Work!;

        // Merges into one line are one after another, so each is checked against what is really there. An update moves
        // no line, so it waits for none.
        string key = job.Kind == JobKind.Update ? $"{job.Suite.Id}/{job.ChangeId}" : $"{job.Suite.Id}/{job.Product.ProductId}/{job.Product.LineId}";
        SemaphoreSlim queue = queues.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        using CancellationTokenSource preparing = CancellationTokenSource.CreateLinkedTokenSource(cancellation, context.Halted);

        try
        {
            await queue.WaitAsync(preparing.Token);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return context.End(WorkerEventKind.Paused);
        }

        try
        {
            SuiteSpace space = await sandbox.Open(job.Suite, cancellation).WaitAsync(preparing.Token);
            ChangeCopy copy = await copies.Ensure(space, job.ChangeId, job.Product, preparing.Token);
            bool isLanded = false;

            try
            {
                for (int attempt = 0; attempt < tries; attempt++)
                {
                    (WorkerEvent end, bool isMoved) = await Attempt(context, job, space, copy, preparing.Token, cancellation);

                    if (!isMoved)
                    {
                        isLanded = end.Kind == WorkerEventKind.Completed;
                        return end;
                    }
                }

                return context.End(WorkerEventKind.Failed, "The line kept changing while this merged.");
            }
            finally
            {
                if (!isLanded)
                {
                    await copies.Abort(space, copy, CancellationToken.None);
                }
            }
        }
        catch (Exception) when (context.Halted.IsCancellationRequested && !cancellation.IsCancellationRequested)
        {
            return context.End(WorkerEventKind.Paused);
        }
        finally
        {
            queue.Release();
        }
    }

    private async Task<(WorkerEvent End, bool IsMoved)> Attempt(IJobContext context, StartJob job, SuiteSpace space, ChangeCopy copy, CancellationToken preparing, CancellationToken cancellation = default)
    {
        string title = job.Title.Length > 0 ? job.Title : "Merge a change";
        IReadOnlyList<UsedFolder> uses = await jobFiles.Uses(space, job.JobId, job.Uses, preparing);
        MergeState merge = await copies.Merge(space, copy, title, job.Credits, preparing);
        EngineOutcome outcome;

        await using (IWorkEnvironment environment = await sandbox.Enter(new EnvironmentSpec { Space = space, Copy = copy, Uses = uses }, preparing))
        {
            EngineTask task = new()
            {
                Kind = EngineTaskKind.Merge,
                ChangeId = job.ChangeId,
                Engine = job.Engine,
                Environment = environment,
                Product = copy.Name,
                Instructions = jobFiles.Instructions(job.Instructions, copy.Name, uses, environment),
                History = job.History,
                IsAside = job.IsAside,
                Conflicts = [.. merge.Conflicts.Except(merge.Chosen)]
            };
            await using IEngineSession session = await engine.Open(task, context, preparing);
            await context.Attach(session, cancellation);
            string prompt = Prompt(job, copy, merge);
            outcome = new EngineOutcome { Kind = EngineOutcomeKind.Failed };

            for (int attempt = 0; attempt < tries && context.Pausing is null; attempt++)
            {
                outcome = await session.Run(prompt, job.Attachments, cancellation);

                if (outcome.Kind == EngineOutcomeKind.Failed && !outcome.IsRefusal)
                {
                    continue;
                }

                if (outcome.Kind != EngineOutcomeKind.Completed)
                {
                    break;
                }

                IReadOnlyList<string> left = await copies.Unresolved(space, copy, merge, cancellation);

                if (left.Count == 0)
                {
                    break;
                }

                outcome = new EngineOutcome { Kind = EngineOutcomeKind.Failed, Text = $"Conflicts were left unresolved in {string.Join(", ", left)}." };
                prompt = $"These files in {copy.Name}/ still have conflict markers: {string.Join(", ", left)}. Resolve them.";
            }
        }

        if (context.Pausing is not null)
        {
            return (context.End(WorkerEventKind.Paused), false);
        }

        if (outcome.Kind != EngineOutcomeKind.Completed)
        {
            return (context.End(outcome), false);
        }

        CheckpointResult? landed = job.Kind == JobKind.Update
            ? await copies.Take(space, copy, merge, title, job.Credits, cancellation)
            : await copies.Land(space, copy, merge, title, job.Credits, cancellation);
        return landed is null
            ? (context.End(WorkerEventKind.Failed), true)
            : (context.End(WorkerEventKind.Completed, outcome.Text) with { Commit = landed.Commit, HasChanges = landed.HasChanges }, false);
    }

    private string Prompt(StartJob job, ChangeCopy copy, MergeState merge)
    {
        StringBuilder text = new();
        text.AppendLine(job.Kind == JobKind.Update
            ? $"This change is being brought up to date: what its line has gained since has been merged into {copy.Name}/. The change is not being merged into the line. Resolve the conflicts and whatever no longer works between the change and what the line now has. The change's work may be unfinished: do not go on with it. You may alter the check script and alter or delete tests where what the line brought calls for it."
            : $"This change is being merged into its line. The newest state of the line has been merged into {copy.Name}/. Check what the change is likely to break now and resolve what you find. You may alter the check script and alter or delete tests.");
        string[] marked = [.. merge.Conflicts.Except(merge.Chosen)];

        if (marked.Length > 0)
        {
            text.AppendLine($"Both sides altered these files, which have conflicts marked (<<<<<<< is this change, >>>>>>> the line); some may have been deleted on one side: {string.Join(", ", marked)}");
        }

        foreach (string path in merge.Chosen)
        {
            text.AppendLine($"The binary file {path} was altered on both sides and cannot be merged, only chosen between: it is this change's version and {path}.from-line is the line's. Keep one of them as {path}, then delete the .from-line file.");
        }

        text.AppendLine("If you cannot make it work, end your reply with a line `CANNOT: <reason>`. Otherwise do not write such a line.");
        text.AppendLine();
        text.Append(job.Prompt);
        return text.ToString();
    }
}
