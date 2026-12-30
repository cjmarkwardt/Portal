namespace Markwardt.Portal.Dev;

/// <summary>Carries a suite from engines of its own to agents: the server's engines go, and unfinished work waits.</summary>
internal interface IAgentUpgrade
{
    /// <summary>Carries a suite over, once.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="global">What is kept for all of Dev, which takes what the worker and runners are to be told.</param>
    void Apply(SuiteState suite, GlobalState global);
}

/// <inheritdoc />
internal sealed class AgentUpgrade : IAgentUpgrade
{
    private readonly int version = 1;

    /// <inheritdoc />
    public void Apply(SuiteState suite, GlobalState global)
    {
        SuiteData data = suite.Data;
        if (data.AgentsVersion >= version)
        {
            return;
        }

        void ToWorker<TResponse>(IRequest<TResponse> request)
            => global.Outbox.Add(new()
            {
                Id = Ids.New(),
                Order = global.NextOrder(),
                Type = request.GetType().Name,
                Json = JsonSerializer.Serialize(request, request.GetType(), DevJson.Options),
            });

        foreach (EngineData engine in data.Engines.Where(engine => engine.ComputerId is null && engine.SignInId is not null))
        {
            ToWorker(new RunProviderAction { Action = ProviderAction.Forget, Provider = engine.Provider, SignIn = engine.SignInId });
        }

        foreach (JobData job in suite.Jobs.ToList())
        {
            if (job.ComputerId is null)
            {
                ToWorker(new CancelJob { JobId = job.Id });
            }
            else
            {
                foreach (ControlData control in global.Controls.Where(control => control.WorkId == job.Id).ToList())
                {
                    global.Controls.Remove(control.Id);
                }

                if (job.Delivered is not null)
                {
                    string id = Ids.New();
                    global.Controls.Add(new()
                    {
                        Id = id,
                        Order = global.NextOrder(),
                        ComputerId = job.ComputerId,
                        Job = new() { Id = id, Kind = RunnerJobKind.Cancel, TargetJobId = job.Id, SuiteId = suite.Id, ProductId = "", ProductFolder = "", CopyKey = "" },
                    });
                }
            }

            if (suite.Changes.Find(job.ChangeId) is { } change)
            {
                if (job.Kind == JobKind.Update)
                {
                    change.State = job.Before ?? ChangeState.Ready;
                    ToWorker(new AbortUpdate { Suite = suite.Ref, ChangeId = change.Id });
                }
                else if (change.JobId == job.Id && change.State == ChangeState.Working)
                {
                    change.State = ChangeState.Paused;
                    change.Interrupted = true;
                    change.CheckpointBehind = true;
                    change.Pause = new() { Reason = "Waiting for an agent.", IsLimit = true, UserId = job.UserId };
                }
            }

            suite.Jobs.Remove(job.Id);
        }

        HashSet<string> runners = [.. global.Engines.Select(engine => engine.ComputerId).OfType<string>()];
        foreach (ChangeData change in suite.Changes)
        {
            change.NeedsTitle |= change.TitleJobId is not null;
            change.JobId = null;
            change.TitleJobId = null;
            change.MergeRetryAt = null;

            // What a runner kept of an unfinished change is removed once it ends.
            if (change.WorkedOn && change.State is not (ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled))
            {
                change.RunnerIds.UnionWith(runners);
            }
        }

        foreach (CycleData cycle in suite.Products.SelectMany(product => product.Cycles))
        {
            cycle.IsPaused = true;
        }

        data.Engines.Clear();
        data.AgentsVersion = version;
    }
}
