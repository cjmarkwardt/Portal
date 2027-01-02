namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Has the virtual machine there while this computer has an engine, and for a while after, so that adding one again
/// fetches nothing.
/// </summary>
internal interface IIsolationKeeper
{
    /// <summary>Sets the virtual machine up, stops it or removes it, as is due.</summary>
    /// <param name="isNeeded">Whether there is an engine to run in it.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether it was set up, which Dev is to hear of.</returns>
    Task<bool> Follow(bool isNeeded, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="configs">Remembers since when there has been no engine.</param>
/// <param name="isolation">Sets the virtual machine up.</param>
/// <param name="worker">Stops and removes it.</param>
/// <param name="time">The clock.</param>
internal sealed class IsolationKeeper(RunnerPaths paths, IConfigStore configs, IIsolationState isolation, ILocalWorker worker, TimeProvider time) : IIsolationKeeper
{
    private readonly TimeSpan kept = TimeSpan.FromDays(14);

    private readonly SemaphoreSlim gate = new(1, 1);

    // What was last made so, or nothing while it waits to be removed.
    private bool? isThere;

    /// <inheritdoc />
    public async Task<bool> Follow(bool isNeeded, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            if (isThere == isNeeded)
            {
                return false;
            }

            if (isNeeded)
            {
                await configs.Change(config => config! with { EnginesGone = null }, cancellation);
                await isolation.SetUp(cancellation);
                isThere = true;
                return true;
            }

            isThere = null;
            if (!Directory.Exists(paths.Worker))
            {
                isThere = false;
                return false;
            }

            DateTimeOffset now = time.GetUtcNow();
            if ((await configs.Read(cancellation))?.EnginesGone is not { } gone)
            {
                await worker.Send(new RemoveIsolation { IsKept = true }, cancellation);
                await configs.Change(config => config! with { EnginesGone = now }, cancellation);
                return false;
            }

            if (now - gone >= kept)
            {
                await worker.Send(new RemoveIsolation(), cancellation);
                Folders.Delete(paths.Suites);
                isThere = false;
            }

            return false;
        }
        finally
        {
            gate.Release();
        }
    }
}
