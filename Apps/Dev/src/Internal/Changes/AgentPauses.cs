namespace Markwardt.Portal.Dev;

/// <summary>Pauses agents and has them go on; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IAgentPauses
{
    /// <summary>
    /// Pauses an agent, which stops at once everything that runs through it, or has it go on. What was stopped and what
    /// came meanwhile waits, and is taken up by the next tick that finds the agent available.
    /// </summary>
    /// <param name="agent">The agent.</param>
    /// <param name="isPaused">Whether it is paused.</param>
    void Set(AgentData agent, bool isPaused);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="machine">The change states.</param>
/// <param name="releases">The releases.</param>
/// <param name="cycles">The missions.</param>
/// <param name="chats">The side chats.</param>
/// <param name="jobs">The jobs.</param>
internal sealed class AgentPauses(IStore store, IChangeMachine machine, IReleases releases, ICycles cycles, ISideChats chats, IJobs jobs) : IAgentPauses
{
    /// <inheritdoc />
    public void Set(AgentData agent, bool isPaused)
    {
        // Set first, so that nothing stopped is given back to it.
        agent.IsPaused = isPaused;
        if (!isPaused)
        {
            return;
        }

        foreach (SuiteState suite in store.Suites.ToList())
        {
            foreach (JobData job in suite.Jobs.Where(job => Uses(job, agent.Id)).ToList())
            {
                Stop(suite, job);
            }
        }
    }

    private bool Uses(JobData job, string agentId)
        => job.AgentId == agentId || job.AgentIds.Contains(agentId) || job.Helpers.Any(helper => helper.AgentIds.Contains(agentId));

    private void Stop(SuiteState suite, JobData job)
    {
        if (job.CycleId is not null)
        {
            jobs.Cancel(suite, job);
            cycles.Ended(suite, job, null, null, true);
        }
        else if (job.Kind == JobKind.Chat)
        {
            chats.Postpone(suite, job);
        }
        else if (job.ReleaseId is null)
        {
            machine.Suspend(suite, job);
        }
        else if (job is not { Step: ReleaseStep.Deploy, Delivered: not null })
        {
            // A deploy that is cut off halfway would leave its target broken, so one under way is let finish.
            releases.CutOff(suite, job);
        }
    }
}
