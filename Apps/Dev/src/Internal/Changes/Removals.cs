namespace Markwardt.Portal.Dev;

/// <summary>
/// Engines and agents leaving suites and going for good; only within <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IRemovals
{
    /// <summary>Removes an engine: every agent loses it, work on it is cut off and its runner forgets it.</summary>
    /// <param name="engine">The engine.</param>
    void Delete(EngineData engine);

    /// <summary>Removes an image engine, which every agent loses.</summary>
    /// <param name="engine">The image engine.</param>
    void Delete(ImageEngineData engine);

    /// <summary>Removes a personal agent from every suite and every agent that borrows it or has it help.</summary>
    /// <param name="agent">The agent.</param>
    void Delete(AgentData agent);

    /// <summary>Takes a personal or suite agent out of a suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">The agent.</param>
    void Leave(SuiteState suite, string agentId);

    /// <summary>Drops an agent that is no longer shared from the defaults of the suite and its products.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">The agent.</param>
    void Unshare(SuiteState suite, string agentId);

    /// <summary>Takes out of a suite the agents of those who are no longer a Host anywhere in it.</summary>
    /// <param name="suite">The suite.</param>
    void Prune(SuiteState suite);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="machine">The change states.</param>
/// <param name="releases">The releases.</param>
/// <param name="link">Tells the runners.</param>
/// <param name="notifier">Takes back what was told of engines.</param>
internal sealed class Removals(IStore store, IAccess access, IPeople people, IChangeMachine machine, IReleases releases, IRunnerLink link, INotifier notifier) : IRemovals
{
    /// <inheritdoc />
    public void Delete(EngineData engine)
    {
        store.Global.Engines.Remove(engine.Id);
        notifier.Withdraw($"engine:{engine.Id}");
        foreach (AgentData agent in store.Global.Agents.ToList())
        {
            Strip(agent, target => target.EngineId == engine.Id);
        }

        foreach (SuiteState suite in store.Suites.ToList())
        {
            foreach (ChangeData change in suite.Changes.Where(change => change.Sessions.ContainsKey(engine.Id) || change.Target?.EngineId == engine.Id).ToList())
            {
                change.Sessions.Remove(engine.Id);
            }

            foreach (JobData job in suite.Jobs.Where(job => job.EngineId == engine.Id).ToList())
            {
                if (job.ReleaseId is null)
                {
                    machine.CutOff(suite, job, "Its text engine was removed.");
                }
                else
                {
                    releases.CutOff(suite, job);
                }
            }
        }

        // A sign-in another engine of the runner shares stays on it.
        string? signIn = store.Global.Engines.Any(other => other.ComputerId == engine.ComputerId && other.SignInId == engine.SignInId) ? null : engine.SignInId;
        if (store.Global.Runners.Find(engine.ComputerId) is { IsRemoved: false })
        {
            string id = Ids.New();
            link.Queue(new()
            {
                Id = id,
                ComputerId = engine.ComputerId!,
                Job = new() { Id = id, Kind = RunnerJobKind.Forget, SuiteId = "", ProductId = "", ProductFolder = "", CopyKey = "", EngineId = engine.Id, SignInId = signIn },
            });
        }
    }

    /// <inheritdoc />
    public void Delete(ImageEngineData engine)
    {
        store.Global.ImageEngines.Remove(engine.Id);
        notifier.Withdraw($"engine:{engine.Id}");
        notifier.Withdraw($"engine:{engine.Id}:models");
        foreach (AgentData agent in store.Global.Agents.Where(agent => agent.ImageEngineId == engine.Id))
        {
            (agent.ImageEngineId, agent.ImageModel, agent.ImageQuality, agent.EditsImages) = (null, null, null, false);
        }

        if (store.Global.Runners.Find(engine.ComputerId) is { IsRemoved: false })
        {
            string id = Ids.New();
            link.Queue(new()
            {
                Id = id,
                ComputerId = engine.ComputerId,
                Job = new() { Id = id, Kind = RunnerJobKind.Forget, SuiteId = "", ProductId = "", ProductFolder = "", CopyKey = "", EngineId = engine.Id },
            });
        }
    }

    /// <inheritdoc />
    public void Delete(AgentData agent)
    {
        foreach (SuiteState suite in store.Suites.Where(suite => suite.Data.Added.ContainsKey(agent.Id)).ToList())
        {
            Leave(suite, agent.Id);
        }

        store.Global.Agents.Remove(agent.Id);
        foreach (AgentData other in store.Global.Agents)
        {
            Strip(other, target => target.AgentId == agent.Id);
            if (other.Helpers.Any(helper => helper.AgentId == agent.Id))
            {
                other.Helpers = [.. other.Helpers.Where(helper => helper.AgentId != agent.Id)];
            }
        }
    }

    /// <inheritdoc />
    public void Leave(SuiteState suite, string agentId)
    {
        if (!suite.Data.Added.Remove(agentId) && suite.Data.Agents.RemoveAll(agent => agent.Id == agentId) == 0)
        {
            return;
        }

        Unshare(suite, agentId);
        foreach (AgentData agent in suite.Data.Agents)
        {
            Strip(agent, target => target.AgentId == agentId);
        }

        // Work under way for it ends, and the change waits for another agent to be chosen.
        foreach (JobData job in suite.Jobs.Where(job => job.AgentId == agentId).ToList())
        {
            if (job.ReleaseId is null)
            {
                machine.CutOff(suite, job, "Its agent left the suite.");
            }
            else
            {
                releases.CutOff(suite, job);
            }
        }
    }

    /// <inheritdoc />
    public void Unshare(SuiteState suite, string agentId)
    {
        if (suite.Data.Agents.Any(agent => agent.Id == agentId))
        {
            return;
        }

        foreach (Dictionary<DefaultUse, List<List<string>>> defaults in suite.Products.Where(product => product.Defaults.Count > 0).Select(product => product.Defaults).Append(suite.Data.Defaults))
        {
            foreach ((DefaultUse use, List<List<string>> groups) in defaults.ToList())
            {
                groups.ForEach(group => group.Remove(agentId));
                groups.RemoveAll(group => group.Count == 0);
                if (groups.Count == 0)
                {
                    defaults.Remove(use);
                }
            }
        }
    }

    /// <inheritdoc />
    public void Prune(SuiteState suite)
    {
        foreach (string agentId in suite.Data.Added.Keys.ToList())
        {
            if (store.Global.Agents.Find(agentId) is not { } agent || people.Known(agent.OwnerId) is null
                || !access.Actual(() => access.HasAnywhere(suite, agent.OwnerId, PermissionKeys.AddAgents)))
            {
                Leave(suite, agentId);
            }
        }
    }

    // Takes targets out of an agent, and the groups that are left with none.
    private void Strip(AgentData agent, Func<AgentTarget, bool> isGone)
        => agent.Groups = [.. agent.Groups.Select(group => (IReadOnlyList<AgentTarget>)[.. group.Where(target => !isGone(target))]).Where(group => group.Count > 0)];
}
