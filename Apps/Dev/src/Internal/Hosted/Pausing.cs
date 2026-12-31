namespace Markwardt.Portal.Dev;

/// <summary>Brings Dev to rest before maintenance.</summary>
internal interface IPausing
{
    /// <summary>Pauses AI work under way so that it goes on afterwards, and ends what else writes.</summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task, which ends once runners have answered or been waited for long enough.</returns>
    Task Enter(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="maintenance">Stops the background work.</param>
/// <param name="jobs">The jobs.</param>
/// <param name="machine">The change states.</param>
/// <param name="releases">The releases.</param>
/// <param name="imports">The products being imported.</param>
/// <param name="desk">The Help conversations.</param>
/// <param name="scheduler">Waits for what is under way.</param>
internal sealed class Pausing(IStore store, IMaintenance maintenance, IJobs jobs, IChangeMachine machine, IReleases releases, IImports imports, IHelpDesk desk, IScheduler scheduler) : IPausing
{
    private readonly TimeSpan patience = TimeSpan.FromSeconds(15);
    private readonly TimeSpan look = TimeSpan.FromMilliseconds(100);

    /// <inheritdoc />
    public async Task Enter(CancellationToken cancellation = default)
    {
        maintenance.Begin();
        desk.StopAll();
        await store.Run(Hold, cancellation);

        Stopwatch waited = Stopwatch.StartNew();
        while (waited.Elapsed < patience && await store.Run(() => store.Suites.Any(suite => suite.Jobs.Any(job => job.IsHeld)), cancellation))
        {
            await Task.Delay(look, cancellation);
        }

        await desk.Settle().WaitAsync(cancellation);
        await scheduler.Settle().WaitAsync(cancellation);
    }

    private void Hold()
    {
        imports.Interrupt("The portal went into maintenance while it was imported.");
        foreach (SuiteState suite in store.Suites.ToList())
        {
            foreach (JobData job in suite.Jobs.Where(job => job.ComputerId is not null && job.Delivered is not null).ToList())
            {
                if (suite.Changes.Find(job.ChangeId) is not { } change)
                {
                    if (job.Kind is JobKind.Highlights or JobKind.Work)
                    {
                        releases.CutOff(suite, job);
                    }
                }
                else if (job.Kind == JobKind.Work)
                {
                    job.IsHeld = true;
                    job.Pausing = true;
                    jobs.Pause(suite, job, true);
                }
                else if (job.Kind is JobKind.Merge or JobKind.Update && change.JobId == job.Id)
                {
                    machine.Defer(suite, change, job);
                }
            }
        }
    }
}
