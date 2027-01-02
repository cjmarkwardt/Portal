namespace Markwardt.Portal.Dev;

/// <summary>Requests about agents: a person's own, and those of suites.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="agents">The agents.</param>
/// <param name="views">What is shown of agents.</param>
/// <param name="removals">Removes agents.</param>
/// <param name="pauses">Pauses agents.</param>
/// <param name="machine">The change states.</param>
/// <param name="releases">The releases.</param>
/// <param name="engines">The engines.</param>
/// <param name="rules">What engines are held to.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="link">Which runners are connected.</param>
/// <param name="asks">Asks runners what only they know.</param>
/// <param name="time">The clock.</param>
internal sealed class AgentHandlers(IStore store, IGuard guard, IAccess access, IPeople people, IAgents agents, IAgentViews views, IRemovals removals, IAgentPauses pauses, IChangeMachine machine, IReleases releases, IEngines engines, IEngineRules rules, IEngineLimits limits, IRunnerLink link, IRunnerAsks asks, TimeProvider time) : IHandlers
{
    // When each was last read, as a page may ask often.
    private readonly ConcurrentDictionary<string, DateTimeOffset> readings = new();

    private readonly int mostHelpers = 10;

    private readonly int longestPurpose = 200;

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetAgents, AgentsView>((_, caller) => Own(caller.Require().Id));
        rpc.Run<SaveAgent, IdResult>(Save);
        rpc.Do<RemoveAgent>(Remove);
        rpc.Do<PauseAgent>(Pause);
        rpc.Run<GetSuiteAgents, SuiteAgentsView>((request, caller) => Page(guard.Suite(request.SuiteId, caller), caller.Require().Id));
        rpc.Do<AddSuiteAgent>(Add);
        rpc.Do<SaveAgentDefault>(SaveDefault);
        rpc.Add<ReadAgentUsage, Done>(ReadUsage);
        rpc.Do<SetAgent>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.RunAi, item.Product);
            guard.Active(item);
            if (agents.Find(item.Suite, request.AgentId) is null || !agents.MayPut(item.Suite, caller.Require().Id, request.AgentId))
            {
                throw DevException.Forbidden("That agent is not one you may choose.");
            }

            machine.Switch(item.Suite, item.Change, request.AgentId, caller.Require().Id);
        });
        rpc.Do<SetOthersCanUse>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            if (agents.Find(item.Suite, item.Change.AgentId) is not { } agent || agent.OwnerId != caller.Require().Id)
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
                IsPaused = agent.IsPaused,
                Usage = agents.Usage(agents.Leaves(agent), userId),
            })],
            Engines = [.. store.Global.Engines.Where(engine => engine.OwnerId == userId).OrderBy(engine => engine.Name).Select(engine => new EngineChoice
            {
                Id = engine.Id,
                Name = engine.Name,
                Provider = engine.Provider,
                RunnerName = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "",
                IsOnline = link.IsOnline(engine.ComputerId!),
                Models = engine.Offered,
                General = engine.General,
            })],
            ImageEngines = [.. store.Global.ImageEngines.Where(engine => engine.OwnerId == userId).OrderBy(engine => engine.Name).Select(engine => new ImageChoice
            {
                Id = engine.Id,
                Name = engine.Name,
                RunnerName = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "",
                IsLocal = engine.IsLocal,
            })],
        };

    // What an agent points at is shown only to whoever may edit it.
    private AgentInfo Info(AgentData agent, bool isWhole)
        => !isWhole ? new() { Id = agent.Id, Name = agent.Name } : new()
        {
            Id = agent.Id,
            Name = agent.Name,
            Groups = agent.Groups,
            ImageEngineId = agent.ImageEngineId,
            ImageQuality = agent.ImageQuality,
            EditsImages = agent.EditsImages,
            MaxSessions = agent.MaxSessions,
            Helpers = agent.Helpers,
            HelpsItself = agent.HelpsItself,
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
            IsPaused = agent.IsPaused,
            CanShare = added is not null && isOwn,
            CanRemove = isSuite ? manages : added is not null && (isOwn || manages),
            UnsharedHelpers = isOwn && !isSuite ? [.. SharedAlong(suite, agent).Select(helper => helper.Name)] : [],
            Usage = agents.Usage(suite, agent.Id, use),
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
                .Select(agent => new AgentView { Agent = Info(agent, false), UnsharedHelpers = [.. SharedAlong(suite, agent).Select(helper => helper.Name)] })],
            Targets = manages ? [.. open.Select(agent => views.Choice(suite, agent, use))] : [],
            Open = [.. open.Select(agent => views.Choice(suite, agent, use))],
            Defaults = Shown(data.Defaults),
            Products = data.IsSingle ? [] : [.. suite.Products.Where(product => product.State == LifeState.Active).OrderBy(product => product.Name)
                .Select(product => new ProductDefaults { ProductId = product.Id, ProductName = product.Name, Defaults = Shown(product.Defaults) })],
            CanAdd = canAdd,
            CanManage = manages,
            IsSingle = data.IsSingle,
        };
    }

    private IReadOnlyList<AgentDefault> Shown(Dictionary<DefaultUse, List<List<string>>> defaults)
        => [.. defaults.OrderBy(item => item.Key).Select(item => new AgentDefault { Use = item.Key, Groups = [.. item.Value.Select(group => group.ToList())] })];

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
            Groups = [.. info.Groups.Where(group => group.Count > 0)],
            ImageEngineId = info.ImageEngineId,
            ImageQuality = info.ImageEngineId is null ? null : info.ImageQuality,
            EditsImages = info.ImageEngineId is not null && info.EditsImages,
            MaxSessions = info.MaxSessions,
            Helpers = [.. info.Helpers.Select(helper => new AgentHelper { AgentId = helper.AgentId, Purpose = helper.Purpose.ReplaceLineEndings(" ").Trim() })],
            HelpsItself = info.HelpsItself,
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
            saved.Groups = agent.Groups;
            saved.ImageEngineId = agent.ImageEngineId;
            saved.ImageQuality = agent.ImageQuality;
            saved.EditsImages = agent.EditsImages;
            saved.MaxSessions = agent.MaxSessions;
            saved.Helpers = agent.Helpers;
            saved.HelpsItself = agent.HelpsItself;
        }

        if (suite is not null)
        {
            suite.Data.Defaults.TryAdd(DefaultUse.NewChanges, [[agent.Id]]);
        }

        return new() { Id = agent.Id };
    }

    private void Check(AgentData agent, SuiteState? suite, string userId)
    {
        if (agent.MaxSessions is <= 0 or > 100)
        {
            throw new DevException("An agent's sessions at once are from 1 to 100, or left empty.");
        }

        if (agent.Name.Length is 0 or > 80 || agent.Groups.Count > 10 || agent.Groups.Any(group => group.Count > 20))
        {
            throw new DevException("An agent needs a name of up to 80 characters, and at most 10 groups of 20.");
        }

        AgentData? Named(string? agentId)
            => agentId == agent.Id ? agent
                : suite is null ? store.Global.Agents.Find(agentId) is { } own && own.OwnerId == userId ? own : null
                : agentId is not null && agents.IsOpen(suite, agentId) ? agents.Find(suite, agentId) : null;

        foreach (AgentTarget target in agent.Groups.SelectMany(group => group))
        {
            bool isEngine = suite is null && engines.Find(target.EngineId) is { } engine && engine.OwnerId == userId;
            if (!isEngine && (target.EngineId is not null || Named(target.AgentId) is null))
            {
                throw new DevException(suite is null ? "An agent points at your own engines and agents." : "A suite agent points at agents of the suite.");
            }

            if (target.Model is { Length: > 200 } || target.Effort is { Length: > 40 })
            {
                throw new DevException("That model is not one there is.");
            }

            if ((target.Model.IsGeneral && !GeneralChoice.Models.Contains(target.Model!)) || (target.Effort.IsGeneral && !GeneralChoice.Efforts.Contains(target.Effort!)))
            {
                throw new DevException("That model is not one there is.");
            }

            if ((target.Model.IsGeneral || target.Effort.IsGeneral) && engines.Find(target.EngineId) is not { Provider: not ProviderKind.Local })
            {
                throw new DevException("A local model is chosen by its name.");
            }
        }

        if (agent.ImageEngineId is not null && (suite is not null || engines.FindImages(agent.ImageEngineId) is not { } images || images.OwnerId != userId
            || agent.ImageQuality is not (null or "Draft" or "Standard" or "High")))
        {
            throw new DevException("An agent makes images with one of your own image engines.");
        }

        CheckHelpers(agent, suite);

        HashSet<string> done = [];
        bool Reaches(AgentData at)
            => done.Add(at.Id) && at.Groups.SelectMany(group => group).Where(target => target.EngineId is null)
                .Any(target => target.AgentId == agent.Id || (Next(target.AgentId) is { } next && Reaches(next)));

        AgentData? Next(string? agentId)
            => suite is null ? store.Global.Agents.Find(agentId) : agents.Find(suite, agentId);

        // Only what is saved now can close a circle, so looking for a way back to it is enough.
        if (Reaches(agent))
        {
            throw new DevException("An agent may not come to point back to itself.");
        }

        if (suite is null)
        {
            CheckShared(agent);
        }
    }

    private void CheckHelpers(AgentData agent, SuiteState? suite)
    {
        if (agent.Helpers.Count == 0 && !agent.HelpsItself)
        {
            return;
        }

        if (suite is not null)
        {
            throw new DevException("A suite agent has the helpers of the agents it names.");
        }

        if (agent.Helpers.Count > mostHelpers || agent.Helpers.DistinctBy(helper => helper.AgentId).Count() < agent.Helpers.Count)
        {
            throw new DevException($"An agent has at most {mostHelpers} helpers, each once.");
        }

        if (agent.Helpers.Any(helper => helper.Purpose.Length is 0 || helper.Purpose.Length > longestPurpose))
        {
            throw new DevException($"Say what each helper is for in up to {longestPurpose} characters.");
        }

        if (agent.Helpers.Any(helper => helper.AgentId == agent.Id || store.Global.Agents.Find(helper.AgentId) is not { } other || other.OwnerId != agent.OwnerId))
        {
            throw new DevException("An agent's helpers are your other agents.");
        }
    }

    // Saving an agent may leave none that is shared with a helper that is not, be it that one or one that borrows it.
    private void CheckShared(AgentData agent)
    {
        foreach (SuiteState suite in store.Suites)
        {
            foreach (AgentData shared in Shared(suite, agent.OwnerId))
            {
                HashSet<string> before = [.. Unshared(suite, shared).Select(helper => helper.Id)];
                if (Unshared(suite, shared, agent).FirstOrDefault(helper => !before.Contains(helper.Id)) is { } added)
                {
                    throw new DevException($"Share {added.Name} with {suite.Data.Name} first, since {shared.Name} is shared there.");
                }
            }
        }
    }

    private IReadOnlyList<AgentData> Shared(SuiteState suite, string ownerId)
        => [.. suite.Data.Added.Where(added => added.Value.IsShared).Select(added => store.Global.Agents.Find(added.Key)).OfType<AgentData>().Where(agent => agent.OwnerId == ownerId)];

    // What others use an agent for would be done by these too, which its owner has not shared.
    private IReadOnlyList<AgentData> Unshared(SuiteState suite, AgentData agent, AgentData? saving = null)
        => [.. agents.HelpersOf(agent, saving).Where(helper => helper.Id != agent.Id && suite.Data.Added.GetValueOrDefault(helper.Id)?.IsShared != true)];

    // What is shared along is shared like any other, so what helps that is shared along too.
    private IReadOnlyList<AgentData> SharedAlong(SuiteState suite, AgentData agent)
    {
        List<AgentData> along = [];
        void Take(AgentData at)
        {
            foreach (AgentData helper in Unshared(suite, at).Where(helper => helper.Id != agent.Id && !along.Contains(helper)))
            {
                along.Add(helper);
                Take(helper);
            }
        }

        Take(agent);
        return along;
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

    // A Host pauses the suite's own agents, and nobody but its owner a personal one.
    private void Pause(PauseAgent request, Caller caller)
    {
        string userId = caller.Require().Id;
        AgentData? agent;
        if (request.SuiteId is { } suiteId)
        {
            SuiteState suite = guard.Suite(suiteId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageAgents);
            agent = suite.Data.Agents.FirstOrDefault(own => own.Id == request.AgentId);
        }
        else
        {
            agent = store.Global.Agents.Find(request.AgentId) is { } own && own.OwnerId == userId ? own : null;
        }

        pauses.Set(agent ?? throw DevException.Missing("The agent"), request.IsPaused);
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

        CheckSharing(suite, agent, request);
        suite.Data.Added[agent.Id] = new() { IsShared = request.IsShared, OthersCanUse = request.OthersCanUse };
        if (!request.IsShared)
        {
            removals.Unshare(suite, agent.Id);
        }
        else
        {
            suite.Data.Defaults.TryAdd(DefaultUse.NewChanges, [[agent.Id]]);
        }
    }

    private void CheckSharing(SuiteState suite, AgentData agent, AddSuiteAgent request)
    {
        bool isShared = suite.Data.Added.GetValueOrDefault(agent.Id)?.IsShared == true;
        if (isShared && !request.IsShared)
        {
            AgentData? helped = Shared(suite, agent.OwnerId).FirstOrDefault(other => other.Id != agent.Id && agents.HelpersOf(other).Any(helper => helper.Id == agent.Id));
            if (helped is not null)
            {
                throw new DevException($"{agent.Name} helps {helped.Name}, which is shared. Stop sharing that first, or remove {agent.Name} from the suite.");
            }
        }

        if (isShared || !request.IsShared)
        {
            return;
        }

        IReadOnlyList<AgentData> along = SharedAlong(suite, agent);
        if (along.Count > 0 && !request.SharesHelpers)
        {
            throw new DevException($"Share its helpers first: {string.Join(", ", along.Select(helper => helper.Name))}.");
        }

        foreach (AgentData helper in along)
        {
            suite.Data.Added[helper.Id] = new() { IsShared = true, OthersCanUse = suite.Data.Added.GetValueOrDefault(helper.Id)?.OthersCanUse ?? true };
        }
    }

    private void SaveDefault(SaveAgentDefault request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageAgents);
        guard.Active(suite);
        DefaultUse use = request.Default.Use;
        List<List<string>> groups = [.. request.Default.Groups.Select(group => group.Distinct().ToList()).Where(group => group.Count > 0)];
        if (!Enum.IsDefined(use) || groups.Count > 10 || groups.Any(group => group.Count > 20))
        {
            throw new DevException("That is not a default of a suite.");
        }

        if (use == DefaultUse.NewChanges && groups.Sum(group => group.Count) > 1)
        {
            throw new DevException("New changes take one agent.");
        }

        if (groups.SelectMany(group => group).Any(agentId => !agents.IsOpen(suite, agentId)))
        {
            throw new DevException("Choose an agent that everyone who runs AI work may use.");
        }

        Dictionary<DefaultUse, List<List<string>>> defaults = suite.Data.Defaults;
        if (request.ProductId is { } productId && !suite.Data.IsSingle)
        {
            defaults = (suite.Products.Find(productId) ?? throw DevException.Missing("The product")).Defaults;
            if (use == DefaultUse.Help)
            {
                throw new DevException("Help is about the whole suite.");
            }
        }

        if (groups.Count > 0)
        {
            defaults[use] = groups;
        }
        else
        {
            defaults.Remove(use);
        }
    }

    private async Task<Done> ReadUsage(ReadAgentUsage request, Caller caller, CancellationToken cancellation = default)
    {
        List<(string EngineId, string RunnerId, RunnerQuery Query)> ask = await store.Run(() => Due(request, caller), cancellation);
        await Task.WhenAll(ask.Select(async item =>
        {
            ReportAnswer answer = await asks.Ask(item.RunnerId, item.Query, TimeSpan.FromSeconds(30), cancellation: cancellation);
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

    private List<(string EngineId, string RunnerId, RunnerQuery Query)> Due(ReadAgentUsage request, Caller caller)
    {
        string userId = caller.Require().Id;
        IReadOnlyList<IReadOnlyList<AgentLeaf>> groups;
        if (request.SuiteId is { } suiteId)
        {
            SuiteState suite = guard.Suite(suiteId, caller);
            if (!access.HasAnywhere(suite, userId, PermissionKeys.Develop))
            {
                throw DevException.Forbidden("You may not do that.");
            }

            groups = agents.Leaves(suite, request.AgentId);
        }
        else
        {
            groups = store.Global.Agents.Find(request.AgentId) is { } agent && agent.OwnerId == userId
                ? agents.Leaves(agent)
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
                Address = engine.Address,
            }));
        }

        return due;
    }
}
