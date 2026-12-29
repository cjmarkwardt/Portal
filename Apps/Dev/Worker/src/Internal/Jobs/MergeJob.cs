namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Merges a change into its line: the line into the change's copy, the AI checking and resolving, and then the line
/// moved to the result. An update stops short of that: the result stays the change's own. Nothing lands when it fails.
/// </summary>
/// <param name="sandbox">Isolates the work.</param>
/// <param name="copies">The copies of changes.</param>
/// <param name="jobFiles">Puts files in place.</param>
/// <param name="engine">The AI.</param>
/// <param name="prompts">What the AI is told of the merge.</param>
internal sealed class MergeJob(ISandbox sandbox, ICopyStore copies, IJobFiles jobFiles, IEngine engine, IMergePrompts prompts) : IJobRunner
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
        string? rejection = null;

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
            string prompt = prompts.Compose(job.Kind == JobKind.Update, job.MayReject, copy.Name, merge, job.Prompt);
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

                if (job.MayReject && Rejection(outcome.Text) is { } rejected)
                {
                    rejection = rejected;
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

        if (rejection is not null)
        {
            return (context.End(WorkerEventKind.Failed, rejection) with { IsRejection = true }, false);
        }

        CheckpointResult? landed = job.Kind == JobKind.Update
            ? await copies.Take(space, copy, merge, title, job.Credits, cancellation)
            : await copies.Land(space, copy, merge, title, job.Credits, cancellation);
        return landed is null
            ? (context.End(WorkerEventKind.Failed), true)
            : (context.End(WorkerEventKind.Completed, outcome.Text) with { Commit = landed.Commit, HasChanges = landed.HasChanges }, false);
    }

    private string? Rejection(string reply)
        => reply.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("REJECT:", StringComparison.Ordinal))?["REJECT:".Length..].Trim()
            is { Length: > 0 } reason && !reason.Equals("none", StringComparison.OrdinalIgnoreCase) ? reason : null;
}
