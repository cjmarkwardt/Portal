namespace Markwardt.Portal.Dev;

/// <summary>Requests about agents: a person's own, and those of suites.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="agents">The agents.</param>
/// <param name="views">What is shown of agents.</param>
/// <param name="removals">Removes agents.</param>
/// <param name="machine">The change states.</param>
/// <param name="releases">The releases.</param>
/// <param name="engines">The engines.</param>
/// <param name="rules">What engines are held to.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="link">Which runners are connected.</param>
/// <param name="asks">Asks runners what only they know.</param>
/// <param name="time">The clock.</param>
internal sealed class AgentHandlers(IStore store, IGuard guard, IAccess access, IPeople people, IAgents agents, IAgentViews views, IRemovals removals, IChangeMachine machine, IReleases releases, IEngines engines, IEngineRules rules, IEngineLimits limits, IRunnerLink link, IRunnerAsks asks, TimeProvider time) : IHandlers
{
    // Each reading costs a little of the subscription it reads.
    private readonly ConcurrentDictionary<string, DateTimeOffset> readings = new();

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetAgents, AgentsView>((_, caller) => Own(caller.Require().Id));
        rpc.Run<SaveAgent, IdResult>(Save);
        rpc.Do<RemoveAgent>(Remove);
        rpc.Run<GetSuiteAgents, SuiteAgentsView>((request, caller) => Page(guard.Suite(request.SuiteId, caller), caller.Require().Id));
        rpc.Do<AddSuiteAgent>(Add);
        rpc.Do<SaveDefaultAgent>(SaveDefault);
        rpc.Do<SaveSuiteJob>(SaveJob);
        rpc.Add<ReadLevelUsage, Done>(ReadUsage);
        rpc.Do<SetAgent>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.RunAi, item.Product);
            guard.Active(item);
            if (agents.Level(item.Suite, request.Pick) is null || !agents.MayPut(item.Suite, caller.Require().Id, request.Pick.AgentId))
            {
                throw DevException.Forbidden("That agent is not one you may choose.");
            }

            machine.Switch(item.Suite, item.Change, request.Pick, caller.Require().Id);
        });
        rpc.Do<SetOthersCanUse>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            if (agents.Find(item.Suite, item.Change.Agent?.AgentId) is not { } agent || agent.OwnerId != caller.Require().Id)
            {
                throw DevException.Forbidden("Only the owner of its agent says that.");
            }

            item.Change.OthersCanUse = request.Allowed;
            machine.Touch(item.Change, caller.Id);
        });
        rpc.Do<WithdrawMerge>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.Merge, item.Product);
            machine.Unmerge(item.Suite, item.Change, caller.Require().Id);
        });
        rpc.Do<WithdrawRelease>((request, caller) =>
        {
            ReleaseRef item = guard.Release(request.ReleaseId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.ManageReleases, item.Product);
            releases.Withdraw(item.Suite, item.Release);
        });
    }

    private AgentsView Own(string userId)
        => new()
        {
            Agents = [.. store.Global.Agents.Where(agent => agent.OwnerId == userId).OrderBy(agent => agent.Name).Select(agent => new AgentView
            {
                Agent = Info(agent, true),
                CanEdit = true,
                CanRemove = true,
                Usage = [.. agent.Levels.Select(level => agents.Usage(level.Id, agents.Leaves(agent, level), userId))],
            })],
            Engines = [.. store.Global.Engines.Where(engine => engine.OwnerId == userId).OrderBy(engine => engine.Name).Select(engine => new EngineChoice
            {
                Id = engine.Id,
                Name = engine.Name,
                Provider = engine.Provider,
                RunnerName = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "",
                IsOnline = link.IsOnline(engine.ComputerId!),
                Models = engine.Offered,
            })],
            ImageEngines = [.. store.Global.ImageEngines.Where(engine => engine.OwnerId == userId).OrderBy(engine => engine.Name).Select(engine => new ImageChoice
            {
                Id = engine.Id,
                Name = engine.Name,
                RunnerName = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "",
                IsLocal = engine.IsLocal,
                Model = engine.Model,
            })],
        };

    // What a level points at is shown only to whoever may edit it.
    private AgentInfo Info(AgentData agent, bool isWhole)
        => new()
        {
            Id = agent.Id,
            Name = agent.Name,
            DefaultLevelId = agent.DefaultLevelId,
            Levels = isWhole ? agent.Levels : [.. agent.Levels.Select(level => new AgentLevel { Id = level.Id, Name = level.Name })],
        };

    private AgentView View(SuiteState suite, AgentData agent, string userId, bool manages)
    {
        bool isSuite = agent.OwnerId.Length == 0;
        AddedData? added = isSuite ? null : suite.Data.Added.GetValueOrDefault(agent.Id);
        bool isOwn = agent.OwnerId == userId;
        AgentUse use = new() { UserId = userId };
        return new()
        {
            Agent = Info(agent, isSuite ? manages : isOwn),
            Owner = isSuite ? null : people.Person(agent.OwnerId, suite.Data),
            IsSuite = isSuite,
            IsShared = added?.IsShared ?? isSuite,
            OthersCanUse = added?.OthersCanUse ?? isSuite,
            CanEdit = isSuite ? manages : isOwn,
            CanShare = added is not null && isOwn,
            CanRemove = isSuite ? manages : added is not null && (isOwn || manages),
            Usage = [.. agent.Levels.Select(level => agents.Usage(suite, new() { AgentId = agent.Id, LevelId = level.Id }, use))],
        };
    }

    private SuiteAgentsView Page(SuiteState suite, string userId)
    {
        SuiteData data = suite.Data;
        bool manages = access.Has(data, userId, PermissionKeys.ManageAgents);
        bool canAdd = access.HasAnywhere(suite, userId, PermissionKeys.AddAgents);
        if (!manages && !access.HasAnywhere(suite, userId, PermissionKeys.Develop))
        {
            throw DevException.Forbidden("You may not do that.");
        }

        AgentUse use = new() { UserId = userId };
        List<AgentData> added = [.. data.Added.Keys.Select(store.Global.Agents.Find).OfType<AgentData>().OrderBy(agent => agent.Name)];
        IReadOnlyList<AgentData> open = views.Open(suite);
        return new()
        {
            Agents = [.. data.Agents.OrderBy(agent => agent.Name).Concat(added).Select(agent => View(suite, agent, userId, manages))],
            Addable = !canAdd ? [] : [.. store.Global.Agents.Where(agent => agent.OwnerId == userId && !data.Added.ContainsKey(agent.Id))
                .OrderBy(agent => agent.Name)
                .Select(agent => new AgentView { Agent = Info(agent, false) })],
            Targets = manages ? [.. open.Select(agent => views.Choice(suite, agent, use))] : [],
            Open = [.. open.Select(agent => views.Choice(suite, agent, use))],
            Jobs = [.. Enum.GetValues<SuiteJobKind>().Select(kind => new SuiteJob
            {
                Kind = kind,
                Groups = [.. data.JobPicks.GetValueOrDefault(kind)?.Select(group => (IReadOnlyList<AgentPick>)[.. group]) ?? []],
            })],
            Default = data.DefaultAgent,
            Products = data.IsSingle ? [] : [.. suite.Products.Where(product => product.State == LifeState.Active).OrderBy(product => product.Name)
                .Select(product => new ProductDefault { ProductId = product.Id, ProductName = product.Name, Pick = product.DefaultAgent })],
            CanAdd = canAdd,
            CanManage = manages,
            IsSingle = data.IsSingle,
        };
    }

    private IdResult Save(SaveAgent request, Caller caller)
    {
        string userId = caller.Require().Id;
        SuiteState? suite = null;
        if (request.SuiteId is { } suiteId)
        {
            suite = guard.Suite(suiteId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageAgents);
            guard.Active(suite);
        }

        AgentInfo info = request.Agent;
        AgentData? saved = info.Id.Length == 0 ? null
            : suite is null ? store.Global.Agents.Find(info.Id) is { } own && own.OwnerId == userId ? own : throw DevException.Missing("The agent")
            : suite.Data.Agents.FirstOrDefault(agent => agent.Id == info.Id) ?? throw DevException.Missing("The agent");
        AgentData agent = new()
        {
            Id = saved?.Id ?? Ids.New(),
            OwnerId = suite is null ? userId : "",
            Name = info.Name.Trim(),
            DefaultLevelId = info.DefaultLevelId,
            Levels = [.. info.Levels.Select(level => level with
            {
                Name = level.Name.Trim(),
                Groups = [.. level.Groups.Where(group => group.Count > 0)],
                ImageModel = level.ImageEngineId is null || string.IsNullOrWhiteSpace(level.ImageModel) ? null : level.ImageModel.Trim(),
                ImageQuality = level.ImageEngineId is null ? null : level.ImageQuality,
            })],
        };
        Check(agent, suite, userId);
        if (saved is null)
        {
            if (suite is null)
            {
                store.Global.Agents.Add(agent);
            }
            else
            {
                suite.Data.Agents.Add(agent);
            }
        }
        else
        {
            saved.Name = agent.Name;
            saved.DefaultLevelId = agent.DefaultLevelId;
            saved.Levels = agent.Levels;
        }

        if (suite is not null)
        {
            suite.Data.DefaultAgent ??= new() { AgentId = agent.Id, LevelId = agent.DefaultLevelId };
        }

        return new() { Id = agent.Id };
    }

    private void Check(AgentData agent, SuiteState? suite, string userId)
    {
        if (agent.Levels.Any(level => level.MaxSessions is <= 0 or > 100))
        {
            throw new DevException("A level's sessions at once are from 1 to 100, or left empty.");
        }

        if (agent.Name.Length is 0 or > 40 || agent.Levels.Count is 0 or > 10
            || agent.Levels.Any(level => level.Name.Length is 0 or > 40 || level.Id.Length != 32 || !level.Id.All(char.IsAsciiHexDigit)
                || level.Groups.Count > 10 || level.Groups.Any(group => group.Count > 20)))
        {
            throw new DevException("An agent needs a name of up to 40 characters and levels with names.");
        }

        if (agent.Levels.Select(level => level.Id).Distinct().Count() != agent.Levels.Count
            || agent.Levels.Select(level => level.Name.ToUpperInvariant()).Distinct().Count() != agent.Levels.Count
            || agent.Levels.All(level => level.Id != agent.DefaultLevelId))
        {
            throw new DevException("Levels need names of their own, one of them the default.");
        }

        AgentData? Named(string? agentId)
            => agentId == agent.Id ? agent
                : suite is null ? store.Global.Agents.Find(agentId) is { } own && own.OwnerId == userId ? own : null
                : agentId is not null && agents.IsOpen(suite, agentId) ? agents.Find(suite, agentId) : null;

        foreach (AgentLevel level in agent.Levels)
        {
            foreach (AgentTarget target in level.Groups.SelectMany(group => group))
            {
                bool isEngine = suite is null && engines.Find(target.EngineId) is { } engine && engine.OwnerId == userId;
                bool isLevel = target.EngineId is null && Named(target.AgentId)?.Levels.Any(item => item.Id == target.LevelId) == true;
                if (!isEngine && !isLevel)
                {
                    throw new DevException(suite is null ? "A level points at your own engines and agents." : "A suite agent's level points at agents of the suite.");
                }

                if (target.Model is { Length: > 200 } || target.Effort is { Length: > 40 })
                {
                    throw new DevException("That model is not one there is.");
                }
            }

            if (level.ImageEngineId is not null && (suite is not null || engines.FindImages(level.ImageEngineId) is not { } images || images.OwnerId != userId
                || level.ImageQuality is not (null or "Draft" or "Standard" or "High")))
            {
                throw new DevException("A level makes images with one of your own image engines.");
            }
        }

        HashSet<(string, string)> done = [];
        bool Circles(AgentData at, AgentLevel level, HashSet<(string, string)> path)
        {
            if (done.Contains((at.Id, level.Id)))
            {
                return false;
            }

            if (!path.Add((at.Id, level.Id)))
            {
                return true;
            }

            foreach (AgentTarget target in level.Groups.SelectMany(group => group).Where(target => target.EngineId is null))
            {
                AgentData? next = target.AgentId == agent.Id ? agent
                    : suite is null ? store.Global.Agents.Find(target.AgentId) : agents.Find(suite, target.AgentId);
                if (next?.Levels.FirstOrDefault(item => item.Id == target.LevelId) is { } named && Circles(next, named, path))
                {
                    return true;
                }
            }

            path.Remove((at.Id, level.Id));
            done.Add((at.Id, level.Id));
            return false;
        }

        if (agent.Levels.Any(level => Circles(agent, level, [])))
        {
            throw new DevException("A level may not come to point back to itself.");
        }
    }

    private void Remove(RemoveAgent request, Caller caller)
    {
        string userId = caller.Require().Id;
        if (request.SuiteId is not { } suiteId)
        {
            removals.Delete(store.Global.Agents.Find(request.AgentId) is { } own && own.OwnerId == userId ? own : throw DevException.Missing("The agent"));
            return;
        }

        SuiteState suite = guard.Suite(suiteId, caller);
        AgentData agent = agents.Find(suite, request.AgentId) ?? throw DevException.Missing("The agent");
        if (agent.OwnerId != userId)
        {
            guard.Require(suite, caller, PermissionKeys.ManageAgents);
        }

        removals.Leave(suite, agent.Id);
    }

    private void Add(AddSuiteAgent request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Active(suite);
        string userId = caller.Require().Id;
        AgentData agent = store.Global.Agents.Find(request.AgentId) is { } own && own.OwnerId == userId ? own : throw DevException.Missing("The agent");
        if (!access.HasAnywhere(suite, userId, PermissionKeys.AddAgents))
        {
            throw DevException.Forbidden("Adding an agent takes being a Host here.");
        }

        suite.Data.Added[agent.Id] = new() { IsShared = request.IsShared, OthersCanUse = request.OthersCanUse };
        if (!request.IsShared)
        {
            removals.Unshare(suite, agent.Id);
        }
        else
        {
            suite.Data.DefaultAgent ??= new() { AgentId = agent.Id, LevelId = agent.DefaultLevelId };
        }
    }

    private AgentPick? Open(SuiteState suite, AgentPick? pick)
        => pick is null || (agents.IsOpen(suite, pick.AgentId) && agents.Level(suite, pick) is not null)
            ? pick
            : throw new DevException("Choose an agent that everyone who runs AI work may use.");

    private void SaveDefault(SaveDefaultAgent request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageAgents);
        guard.Active(suite);
        AgentPick? pick = Open(suite, request.Pick);
        if (request.ProductId is { } productId && !suite.Data.IsSingle)
        {
            (suite.Products.Find(productId) ?? throw DevException.Missing("The product")).DefaultAgent = pick;
        }
        else
        {
            suite.Data.DefaultAgent = pick;
        }
    }

    private void SaveJob(SaveSuiteJob request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageAgents);
        guard.Active(suite);
        if (!Enum.IsDefined(request.Job.Kind) || request.Job.Groups.Count > 10 || request.Job.Groups.Any(group => group.Count > 20))
        {
            throw new DevException("That is not a job of a suite.");
        }

        List<List<AgentPick>> groups = [.. request.Job.Groups.Where(group => group.Count > 0).Select(group => group.Select(pick => Open(suite, pick)!).ToList())];
        if (groups.Count > 0)
        {
            suite.Data.JobPicks[request.Job.Kind] = groups;
        }
        else
        {
            suite.Data.JobPicks.Remove(request.Job.Kind);
        }
    }

    private async Task<Done> ReadUsage(ReadLevelUsage request, Caller caller, CancellationToken cancellation = default)
    {
        List<(string EngineId, string RunnerId, RunnerQuery Query)> ask = await store.Run(() => Due(request, caller), cancellation);
        await Task.WhenAll(ask.Select(async item =>
        {
            ReportAnswer answer = await asks.Ask(item.RunnerId, item.Query, TimeSpan.FromSeconds(30), cancellation);
            if (answer.Usage.Count > 0)
            {
                await store.Run(
                    () =>
                    {
                        if (engines.Find(item.EngineId) is { } engine)
                        {
                            limits.Record(engine, 0, answer.Usage, isWhole: true);
                        }
                    },
                    cancellation);
            }
        }));
        return new();
    }

    private List<(string EngineId, string RunnerId, RunnerQuery Query)> Due(ReadLevelUsage request, Caller caller)
    {
        string userId = caller.Require().Id;
        AgentPick pick = new() { AgentId = request.AgentId, LevelId = request.LevelId };
        IReadOnlyList<IReadOnlyList<AgentLeaf>> groups;
        if (request.SuiteId is { } suiteId)
        {
            SuiteState suite = guard.Suite(suiteId, caller);
            if (!access.HasAnywhere(suite, userId, PermissionKeys.Develop))
            {
                throw DevException.Forbidden("You may not do that.");
            }

            groups = agents.Leaves(suite, pick);
        }
        else
        {
            groups = store.Global.Agents.Find(request.AgentId) is { } agent && agent.OwnerId == userId && agent.Levels.FirstOrDefault(level => level.Id == request.LevelId) is { } level
                ? agents.Leaves(agent, level)
                : [];
        }

        DateTimeOffset now = time.GetUtcNow();
        List<(string, string, RunnerQuery)> due = [];
        foreach (EngineData engine in groups.SelectMany(group => group).Select(leaf => leaf.Engine).DistinctBy(engine => engine.Id))
        {
            if (!rules.SignsIn(engine) || engine.IsUnready || !link.IsOnline(engine.ComputerId!)
                || (readings.TryGetValue(engine.Id, out DateTimeOffset last) && now < last.AddMinutes(1)))
            {
                continue;
            }

            // Noted before the answer, so that others do not ask meanwhile.
            readings[engine.Id] = now;
            due.Add((engine.Id, engine.ComputerId!, new()
            {
                Id = Ids.New(),
                Kind = RunnerQueryKind.Usage,
                Place = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "The runner",
                Provider = engine.Provider,
                EngineId = engine.Id,
                SignInId = engine.SignInId,
            }));
        }

        return due;
    }
}
