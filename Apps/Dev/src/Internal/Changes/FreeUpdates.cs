namespace Markwardt.Portal.Dev;

/// <summary>
/// Updates of changes with no file edits, which the worker carries out at once, with no AI. Only the worker knows
/// whether a change's copy holds edits, as after a pause.
/// </summary>
internal interface IFreeUpdates
{
    /// <summary>
    /// Once what is being done is saved, has the worker bring a change to its line's newest state if it has no file
    /// edits, unless that is under way already; only within <see cref="IStore.Run{T}" />.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change, which has a line.</param>
    /// <param name="conclude">
    /// Takes in what came of it, within <see cref="IStore.Run{T}" />: whether it was brought there, or why the worker
    /// could not say.
    /// </param>
    void Try(SuiteState suite, ChangeData change, Action<SuiteState, ChangeData, bool, string?> conclude);

    /// <summary>Waits for one under way for a change, so that its files are not read half way.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>A task that completes once there is none.</returns>
    Task Settle(string changeId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="logger">Reports failures.</param>
internal sealed class FreeUpdates(IStore store, IWorkerClient worker, ILogger<FreeUpdates> logger) : IFreeUpdates
{
    private readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, TaskCompletionSource> underWay = new();

    /// <inheritdoc />
    public void Try(SuiteState suite, ChangeData change, Action<SuiteState, ChangeData, bool, string?> conclude)
    {
        string suiteId = suite.Id;
        MoveChange request = new() { Suite = suite.Ref, ProductId = change.ProductId, LineId = change.LineId!, ChangeId = change.Id };
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (underWay.TryAdd(change.Id, done))
        {
            store.Defer(_ => Move(suiteId, request, done, conclude));
        }
    }

    /// <inheritdoc />
    public async Task Settle(string changeId, CancellationToken cancellation = default)
    {
        if (underWay.TryGetValue(changeId, out TaskCompletionSource? done))
        {
            await done.Task.WaitAsync(patience, cancellation);
        }
    }

    private async Task Move(string suiteId, MoveChange request, TaskCompletionSource done, Action<SuiteState, ChangeData, bool, string?> conclude)
    {
        try
        {
            bool moved = false;
            string? problem = null;
            try
            {
                moved = (await worker.Send(request)).Moved;
            }
            catch (DevException exception)
            {
                problem = exception.Message;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Updating a change failed.");
                problem = "The update failed.";
            }

            await store.Run(() =>
            {
                underWay.TryRemove(request.ChangeId, out _);
                if (store.Suite(suiteId) is { } suite && suite.Changes.Find(request.ChangeId) is { } change)
                {
                    conclude(suite, change, moved, problem);
                }
            });
        }
        finally
        {
            underWay.TryRemove(request.ChangeId, out _);
            done.TrySetResult();
        }
    }
}
