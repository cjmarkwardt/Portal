namespace Markwardt.Portal.Dev;

/// <summary>Stops what a disabled account's engines are doing and what it set to happen later.</summary>
internal interface IAccountStop
{
    /// <summary>Stops it.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Stop(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="people">The users.</param>
/// <param name="access">The permissions.</param>
/// <param name="machine">The change states.</param>
/// <param name="releases">The releases.</param>
/// <param name="jobs">The jobs.</param>
/// <param name="cycles">The missions, whose planners may be on such an engine.</param>
internal sealed class AccountStop(IStore store, IPeople people, IAccess access, IChangeMachine machine, IReleases releases, IJobs jobs, ICycles cycles) : IAccountStop
{
    /// <inheritdoc />
    public async Task Stop(string userId, CancellationToken cancellation = default)
    {
        await people.Refresh(cancellation: cancellation);
        await store.Run(
            () => access.Actual(() =>
            {
                HashSet<string> engines = [.. store.Global.Engines.Where(engine => engine.OwnerId == userId).Select(engine => engine.Id)];
                foreach (SuiteState suite in store.Suites.ToList())
                {
                    // What was set for later goes first, so that nothing cut off is started again by it.
                    Later(suite, userId);
                    foreach (JobData job in suite.Jobs.Where(job => job.EngineId is { } engine && engines.Contains(engine)).ToList())
                    {
                        if (job.CycleId is not null)
                        {
                            jobs.Cancel(suite, job);
                            cycles.Ended(suite, job, null, "Its engine's owner was disabled.", true);
                        }
                        else if (job.ReleaseId is null)
                        {
                            machine.CutOff(suite, job, "Its engine's owner was disabled.");
                        }
                        else
                        {
                            releases.CutOff(suite, job);
                        }
                    }
                }

                return true;
            }),
            cancellation);
    }

    private void Later(SuiteState suite, string userId)
    {
        foreach (ChangeData change in suite.Changes.ToList())
        {
            foreach (PromptData prompt in change.Queued.Where(prompt => (prompt.UserId ?? prompt.AuthorId) == userId).ToList())
            {
                // Kept as prepared, so that nothing is lost and nothing is sent by itself.
                change.Queued.Remove(prompt);
                prompt.UserId = null;
                change.Prepared.Add(prompt);
            }

            if (change.Loop?.UserId == userId)
            {
                change.Loop = null;
                machine.Note(change, "The loop stopped: who set it was disabled.");
            }

            if (change.Pause is { } pause && pause.UserId == userId)
            {
                pause.ResumeAt = null;
                pause.BelowUsage = null;
                pause.IsLimit = false;
                pause.IsMaintenance = false;
            }

            if (change.AutoCompleteBy == userId)
            {
                change.AutoComplete = false;
            }

            if (change.AutoMergeBy == userId)
            {
                change.AutoMerge = false;
            }

            if (change.UpdateAfter == userId)
            {
                change.UpdateAfter = null;
            }

            if (change.State == ChangeState.Merging && change.MergeUserId == userId)
            {
                machine.Stop(suite, change);
                change.State = ChangeState.Complete;
                change.MergeRequested = null;
                change.MergeRetryAt = null;
                machine.Note(change, "The merge was taken back: who asked for it was disabled.");
            }
        }
    }
}
