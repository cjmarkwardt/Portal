namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Updates of changes whose AI work is done away from the server: the merge and its commit are made here, the resolving
/// elsewhere.
/// </summary>
internal interface ILocalUpdates
{
    /// <summary>Merges the line into the change's copy and keeps the result as a commit.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit and what the AI is to be told.</returns>
    Task<PreparedUpdate> Prepare(SuiteSpace space, PrepareUpdate request, CancellationToken cancellation = default);

    /// <summary>Takes in what was altered and commits the update.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What was altered.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The change's new commit.</returns>
    /// <exception cref="WorkerException">Nothing is prepared, or conflicts are left.</exception>
    Task<CheckpointResult> Apply(SuiteSpace space, ApplyUpdate request, CancellationToken cancellation = default);

    /// <summary>Takes in what was altered and moves the line to the merged result.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What was altered.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>How it ended.</returns>
    Task<MergeOutcome> Merge(SuiteSpace space, ApplyMerge request, CancellationToken cancellation = default);

    /// <summary>Leaves the change as it was, if an update of it is under way.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is.</returns>
    Task Abort(SuiteSpace space, string changeId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="copies">The changes' copies.</param>
/// <param name="prompts">What the AI is told.</param>
internal sealed class LocalUpdates(ICopyStore copies, IMergePrompts prompts) : ILocalUpdates
{
    private readonly string record = "dev-update";

    /// <inheritdoc />
    public async Task<PreparedUpdate> Prepare(SuiteSpace space, PrepareUpdate request, CancellationToken cancellation = default)
    {
        ChangeCopy copy = await copies.Ensure(space, request.ChangeId, request.Product, cancellation);
        MergeState merge = await copies.Merge(space, copy, request.Title, request.Credits, cancellation);
        string commit = await copies.Snapshot(space, copy, request.Credits, cancellation);
        await space.Machine.Shell("printf '%s' \"$2\" > \"$1/$3\"", [space.Metadata(copy.ChangeId), JsonSerializer.Serialize(merge, DevJson.Options), record], cancellation);
        return new() { Commit = commit, Prompt = prompts.Compose(!request.IsMerge, request.MayReject, copy.Name, merge, request.Prompt) };
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Apply(SuiteSpace space, ApplyUpdate request, CancellationToken cancellation = default)
    {
        ApplyWork work = request.Work;
        ChangeCopy copy = await copies.Ensure(space, work.ChangeId, work.Product, cancellation);
        CommandResult kept = await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{space.Metadata(copy.ChangeId)}/{record}"] }, cancellation);
        if (!kept.IsSuccess)
        {
            throw new WorkerException("The update is no longer prepared.");
        }

        MergeState merge = JsonSerializer.Deserialize<MergeState>(kept.Output, DevJson.Options)!;
        bool isTaken = false;
        try
        {
            await copies.Apply(space, copy, work, cancellation);
            IReadOnlyList<string> left = await copies.Unresolved(space, copy, merge, cancellation);
            if (left.Count > 0)
            {
                throw new WorkerException($"Conflicts were left unresolved in {string.Join(", ", left)}.");
            }

            CheckpointResult taken = await copies.Take(space, copy, merge, work.Title, work.Credits, cancellation);
            isTaken = true;
            return taken;
        }
        finally
        {
            if (!isTaken)
            {
                await copies.Abort(space, copy, CancellationToken.None);
            }

            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", $"{space.Metadata(copy.ChangeId)}/{record}"] }, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task<MergeOutcome> Merge(SuiteSpace space, ApplyMerge request, CancellationToken cancellation = default)
    {
        ApplyWork work = request.Work;
        ChangeCopy copy = await copies.Ensure(space, work.ChangeId, work.Product, cancellation);
        CommandResult kept = await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{space.Metadata(copy.ChangeId)}/{record}"] }, cancellation);
        if (!kept.IsSuccess)
        {
            return new() { Problem = "The merge was no longer prepared." };
        }

        MergeState merge = JsonSerializer.Deserialize<MergeState>(kept.Output, DevJson.Options)!;
        bool isLanded = false;
        try
        {
            string prepared = await copies.Snapshot(space, copy, work.Credits, cancellation);
            await copies.Apply(space, copy, work, cancellation);
            IReadOnlyList<string> left = await copies.Unresolved(space, copy, merge, cancellation);
            if (left.Count > 0)
            {
                return new() { Problem = $"Conflicts were left unresolved in {string.Join(", ", left)}." };
            }

            IReadOnlyList<ChangedFile> altered = await copies.Altered(space, copy, prepared, cancellation);
            CheckpointResult? landed = await copies.Land(space, copy, merge, work.Title, work.Credits, cancellation);
            if (landed is null)
            {
                return new() { Problem = "The line changed while it was merged." };
            }

            isLanded = true;
            return new() { Commit = landed.Commit, HasChanges = landed.HasChanges, Altered = altered };
        }
        finally
        {
            if (!isLanded)
            {
                await copies.Abort(space, copy, CancellationToken.None);
            }

            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", $"{space.Metadata(copy.ChangeId)}/{record}"] }, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task Abort(SuiteSpace space, string changeId, CancellationToken cancellation = default)
    {
        if (await copies.Find(space, changeId, cancellation) is { } copy)
        {
            await copies.Abort(space, copy, cancellation);
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", $"{space.Metadata(copy.ChangeId)}/{record}"] }, cancellation);
        }
    }
}
