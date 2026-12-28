namespace Markwardt.Portal.Dev;

/// <summary>Requests about engines.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="views">The views.</param>
/// <param name="people">The users.</param>
/// <param name="worker">The worker.</param>
/// <param name="computers">Asks computers for their models.</param>
/// <param name="machine">Ends the title jobs of a removed engine.</param>
/// <param name="briefs">The engines of changes.</param>
/// <param name="time">The clock.</param>
internal sealed class EngineHandlers(IStore store, IGuard guard, IAccess access, IEngineLimits limits, IViews views, IPeople people, IWorkerClient worker, IComputerModels computers, IChangeMachine machine, IBriefs briefs, TimeProvider time) : IHandlers
{
    private readonly string[] signInHelp =
    [
        "The server's Claude and Codex are installed and signed in under Dev's settings.",
        "For a local engine, sign in on your own computer with claude or codex, or give an API key.",
    ];

    // Each reading costs a little of the subscription it reads.
    private readonly ConcurrentDictionary<string, DateTimeOffset> readings = new();

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<GetEngines, EnginesView>(Engines);
        rpc.Add<ReadEngineUsage, Done>(ReadUsage);
        rpc.Add<SaveEngine, IdResult>(Save);
        rpc.Do<RemoveEngine>(Remove);
        rpc.Do<SaveSuiteDefaults>((request, caller) =>
        {
            SuiteState suite = guard.Suite(request.SuiteId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageEngines);
            if (!suite.Data.Engines.Any(engine => engine.Id == request.EngineId && !engine.IsLocal))
            {
                throw new DevException("A suite needs one of the server's engines as its default.");
            }

            suite.Data.DefaultEngineId = request.EngineId;
        });
        rpc.Add<ListModels, ModelList>(Models);
    }

    private async Task<ModelList> Models(ListModels request, Caller caller, CancellationToken cancellation = default)
    {
        (string? apiKey, Computer? computer) = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                EngineData? engine = suite.Data.Engines.FirstOrDefault(item => item.Id == request.EngineId);
                if (engine is not null)
                {
                    RequireManaged(suite, caller, engine);
                }

                Computer? on = null;
                if (request.ComputerId is not null)
                {
                    if (engine is null)
                    {
                        guard.Require(suite, caller, PermissionKeys.AddEngines);
                    }

                    on = views.Computer(Own(request.ComputerId, caller));
                }
                else if (request.Server is not null || !access.Has(suite.Data, caller.Id, PermissionKeys.AddEngines))
                {
                    // An address is one the server will call, so only those who manage its engines name one.
                    guard.Require(suite, caller, PermissionKeys.ManageEngines);
                }

                // A saved key only goes where its engine runs.
                return (Key(engine?.Provider == request.Provider && engine.IsLocal == (on is not null) ? engine : null, request.ApiKey), on);
            },
            cancellation);
        return await Offer(new() { Provider = request.Provider, ApiKey = apiKey, Server = request.Server }, computer, cancellation);
    }

    // The server's worker answers for the server, and a computer's runner for that computer.
    private Task<ModelList> Offer(ListProviderModels request, Computer? computer, CancellationToken cancellation = default)
        => computer switch
        {
            null => worker.Send(request, cancellation),
            { IsOnline: false } => Task.FromResult(new ModelList { Problem = $"{computer.Name} is not online." }),
            _ => computers.Ask(computer.Id, new() { Id = Ids.New(), Provider = request.Provider, ApiKey = request.ApiKey, Server = request.Server, Place = computer.Name }, cancellation),
        };

    private ComputerData Own(string? computerId, Caller caller)
        => store.Global.Computers.Find(computerId ?? "") is { } own && own.UserId == caller.Id ? own : throw new DevException("Choose one of your computers.");

    private async Task<EnginesView> Engines(GetEngines request, Caller caller, CancellationToken cancellation = default)
    {
        List<(string Id, GetUsage Request)> ask = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                return suite.Data.Engines
                    .Where(engine => HasSubscription(engine)
                        && (access.MayUse(suite.Data, caller.Id, engine) || access.Has(suite.Data, caller.Id, PermissionKeys.ManageEngines)))
                    .Select(Ask)
                    .ToList();
            },
            cancellation);
        Dictionary<string, IReadOnlyList<UsageWindow>> usage = await Read(ask, TimeSpan.FromSeconds(5), cancellation);
        return await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                Record(suite, usage);
                return Page(suite, caller);
            },
            cancellation);
    }

    private async Task<Done> ReadUsage(ReadEngineUsage request, Caller caller, CancellationToken cancellation = default)
    {
        (string SuiteId, (string Id, GetUsage Request) Ask)? due = await store.Run<(string, (string, GetUsage))?>(
            () =>
            {
                ChangeRef item = guard.Change(request.ChangeId, caller);
                if (caller.Id is null || views.Usage(item, caller.Id) is null || briefs.EngineOf(item.Suite, item.Change) is not { } engine
                    || !HasSubscription(engine) || (readings.TryGetValue(engine.Id, out DateTimeOffset last) && time.GetUtcNow() < last.AddMinutes(1)))
                {
                    return null;
                }

                return (item.Suite.Id, Ask(engine));
            },
            cancellation);
        if (due is not { } reading)
        {
            return new();
        }

        // Nobody waits on this one to see the page, so the provider is given longer.
        Dictionary<string, IReadOnlyList<UsageWindow>> usage = await Read([reading.Ask], TimeSpan.FromSeconds(30), cancellation);
        await store.Run(
            () =>
            {
                if (store.Suite(reading.SuiteId) is { } suite)
                {
                    Record(suite, usage);
                }
            },
            cancellation);
        return new();
    }

    // Only a subscription of Claude or Codex can be asked, without work, how much of it is used.
    private bool HasSubscription(EngineData engine)
        => !engine.IsLocal && engine.ApiKey is null && engine.Provider is ProviderKind.Claude or ProviderKind.Codex;

    private (string Id, GetUsage Request) Ask(EngineData engine)
        => (engine.Id, new() { Engine = new() { EngineId = engine.Id, Provider = engine.Provider } });

    private async Task<Dictionary<string, IReadOnlyList<UsageWindow>>> Read(IReadOnlyList<(string Id, GetUsage Request)> ask, TimeSpan patience, CancellationToken cancellation = default)
    {
        Dictionary<string, IReadOnlyList<UsageWindow>> usage = [];
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(patience);
        foreach ((string id, GetUsage next) in ask)
        {
            // Noted before the answer, so that others do not ask meanwhile.
            readings[id] = time.GetUtcNow();
            try
            {
                usage[id] = (await worker.Send(next, limit.Token)).Windows;
            }
            catch (Exception exception) when (exception is DevException or OperationCanceledException && !cancellation.IsCancellationRequested)
            {
                break;
            }
        }

        return usage;
    }

    private void Record(SuiteState suite, Dictionary<string, IReadOnlyList<UsageWindow>> usage)
    {
        foreach ((string id, IReadOnlyList<UsageWindow> windows) in usage)
        {
            if (suite.Data.Engines.FirstOrDefault(engine => engine.Id == id) is { } engine)
            {
                limits.Record(engine, 0, windows);
            }
        }
    }

    private EnginesView Page(SuiteState suite, Caller caller)
    {
        SuiteData data = suite.Data;
        string userId = caller.Require().Id;
        bool manages = access.Has(data, userId, PermissionKeys.ManageEngines);
        bool isMember = data.Members.ContainsKey(userId);
        return new()
        {
            Engines = [.. data.Engines
                .Where(engine => engine.IsLocal ? engine.OwnerId == userId || access.MayUse(data, userId, engine) : isMember || manages || access.MayUse(data, userId, engine))
                .Select(engine =>
                {
                    bool canManage = engine.IsLocal ? engine.OwnerId == userId : manages;
                    bool seesUsage = canManage || access.MayUse(data, userId, engine);
                    return new EngineInfo
                    {
                        Id = engine.Id,
                        Name = engine.Name,
                        Provider = engine.Provider,
                        IsLocal = engine.IsLocal,
                        Owner = engine.OwnerId is null ? null : people.Person(engine.OwnerId),
                        ComputerId = engine.OwnerId == userId ? engine.ComputerId : null,
                        UsesApiKey = engine.ApiKey is not null,
                        Server = canManage ? engine.Server : null,
                        Models = engine.Models,
                        DefaultModel = engine.DefaultModel,
                        DefaultEffort = engine.DefaultEffort,
                        LimitPercent = engine.LimitPercent,
                        LimitTokens = engine.LimitTokens,
                        LimitPeriodHours = engine.LimitPeriodHours,
                        Usage = seesUsage ? limits.Windows(engine) : [],
                        CanManage = canManage,
                    };
                })],
            DefaultEngineId = data.DefaultEngineId,
            CanManage = manages,
            CanAddLocal = access.Has(data, userId, PermissionKeys.AddEngines),
            Computers = [.. store.Global.Computers.Where(computer => computer.UserId == userId && computer.IsIsolationReady).Select(views.Computer)],
            SignInHelp = signInHelp,
        };
    }

    private async Task<IdResult> Save(SaveEngine request, Caller caller, CancellationToken cancellation = default)
    {
        (ListProviderModels Request, Computer? On)? ask = await store.Run(() => Unchecked(request, caller), cancellation);
        ModelList offered = ask is { } question ? await Offer(question.Request, question.On, cancellation) : new();
        return await store.Run(() => Save(request, caller, offered), cancellation);
    }

    // What to ask the provider before an engine is saved: nothing unless a model of Claude or Codex, or one of its efforts, is new.
    private (ListProviderModels Request, Computer? On)? Unchecked(SaveEngine request, Caller caller)
    {
        (_, EngineData? engine) = Saving(request, caller);
        ProviderKind provider = engine?.Provider ?? request.Engine.Provider;
        EngineData? kept = Kept(engine, request.Engine);
        if (!IsListed(provider) || request.Engine.Models.All(model => Saved(kept, model) is not null))
        {
            return null;
        }

        bool isLocal = engine?.IsLocal ?? request.Engine.IsLocal;
        return (new() { Provider = provider, ApiKey = Key(engine, request.Engine.ApiKey) }, isLocal ? views.Computer(Own(request.Engine.ComputerId, caller)) : null);
    }

    // What was saved of a local engine holds for the computer it was read from, not for another.
    private EngineData? Kept(EngineData? engine, EngineInfo info)
        => engine is { IsLocal: true } && engine.ComputerId != info.ComputerId ? null : engine;

    private (SuiteState Suite, EngineData? Engine) Saving(SaveEngine request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        EngineInfo info = request.Engine;
        EngineData? engine = suite.Data.Engines.FirstOrDefault(item => item.Id == info.Id);
        if (info.Id.Length > 0 && engine is null)
        {
            throw DevException.Missing("The engine");
        }

        if (engine is not null)
        {
            RequireManaged(suite, caller, engine);
        }
        else
        {
            guard.Require(suite, caller, info.IsLocal ? PermissionKeys.AddEngines : PermissionKeys.ManageEngines);
        }

        return (suite, engine);
    }

    private void RequireManaged(SuiteState suite, Caller caller, EngineData engine)
    {
        if (!engine.IsLocal)
        {
            guard.Require(suite, caller, PermissionKeys.ManageEngines);
        }
        else if (engine.OwnerId != caller.Id)
        {
            throw DevException.Forbidden("A local engine is managed only by whoever added it.");
        }
    }

    // Claude and Codex say which models they have; those of a local server are written by hand.
    private bool IsListed(ProviderKind provider)
        => provider is ProviderKind.Claude or ProviderKind.Codex;

    // A given key replaces the saved one, an empty one removes it, and none keeps it.
    private string? Key(EngineData? engine, string? given)
        => given is null ? engine?.ApiKey : given.Trim().Length == 0 ? null : given.Trim();

    // What was saved stays as it is, even when the provider no longer offers it.
    private ModelOption? Saved(EngineData? engine, ModelOption model)
        => engine?.Models.FirstOrDefault(item => item.Name == model.Name && item.Efforts.Count == model.Efforts.Count && !item.Efforts.Except(model.Efforts).Any());

    private ModelOption Offered(ProviderKind provider, ModelOption model, ModelList offered)
    {
        ModelOption found = offered.Models.FirstOrDefault(item => item.Name == model.Name)
            ?? throw new DevException(offered.Models.Count == 0 ? offered.Problem ?? $"The models of {provider} could not be read." : $"{provider} does not offer the model {model.Name.Capitalized}.");
        if (model.Efforts.Except(found.Efforts).FirstOrDefault() is { } effort)
        {
            throw new DevException($"The model {model.Name.Capitalized} does not offer the effort {effort.Capitalized}.");
        }

        return model.Efforts.Count == 0 ? found : found with { Efforts = [.. found.Efforts.Where(model.Efforts.Contains)] };
    }

    private IdResult Save(SaveEngine request, Caller caller, ModelList offered)
    {
        (SuiteState suite, EngineData? engine) = Saving(request, caller);
        SuiteData data = suite.Data;
        PortalUser user = caller.Require();
        EngineInfo info = request.Engine;
        bool isLocal = engine?.IsLocal ?? info.IsLocal;

        guard.Active(suite);
        string name = info.Name.Trim();
        if (name.Length is 0 or > 40 || info.LimitPercent is <= 0 or > 100 || info.LimitTokens <= 0 || info.LimitPeriodHours is < 0 or > 24 * 31
            || info.Models.Any(model => string.IsNullOrWhiteSpace(model.Name)) || info.Models.DistinctBy(model => model.Name).Count() < info.Models.Count)
        {
            throw new DevException("An engine needs a name of up to 40 characters, models named once each, and limits above zero.");
        }

        if (isLocal && engine?.ComputerId != info.ComputerId)
        {
            ComputerData computer = Own(info.ComputerId, caller);
            if (!computer.IsIsolationReady)
            {
                throw new DevException($"Set up isolation on {computer.Name} first. {computer.IsolationProblem}".Trim());
            }
        }

        if (engine is null)
        {
            engine = new() { Id = Ids.New(), IsLocal = isLocal, OwnerId = isLocal ? user.Id : null, Provider = info.Provider };
            data.Engines.Add(engine);
        }
        else if (engine.Provider != info.Provider)
        {
            throw new DevException("The provider of an engine cannot be changed. Add another engine.");
        }

        EngineData? kept = Kept(engine, info);
        IReadOnlyList<ModelOption> models = IsListed(engine.Provider)
            ? [.. info.Models.Select(model => Saved(kept, model) ?? Offered(engine.Provider, model, offered))]
            : info.Models;
        ModelOption? preferred = info.DefaultModel is null ? models.FirstOrDefault() : models.FirstOrDefault(model => model.Name == info.DefaultModel);
        if (info.DefaultModel is not null && preferred is null)
        {
            throw new DevException("The default model has to be one of the engine's.");
        }

        if (info.DefaultEffort is not null && preferred?.Efforts.Contains(info.DefaultEffort) != true)
        {
            throw new DevException("The default effort has to be one the default model allows.");
        }

        engine.Name = name;
        engine.DefaultModel = info.DefaultModel;
        engine.DefaultEffort = info.DefaultEffort;
        engine.ComputerId = isLocal ? info.ComputerId : null;
        engine.ApiKey = Key(engine, info.ApiKey);
        engine.Server = string.IsNullOrWhiteSpace(info.Server) ? null : info.Server.Trim();
        engine.Models = [.. models];
        engine.LimitPercent = info.LimitPercent;
        engine.LimitTokens = info.LimitTokens;
        engine.LimitPeriodHours = info.LimitPeriodHours > 0 ? info.LimitPeriodHours : 24;
        if (!engine.IsLocal)
        {
            // The module's own work needs a default, so the first engine that can be one is.
            data.DefaultEngineId ??= engine.Id;
        }

        return new() { Id = engine.Id };
    }

    private void Remove(RemoveEngine request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        EngineData engine = data.Engines.FirstOrDefault(item => item.Id == request.EngineId) ?? throw DevException.Missing("The engine");
        if (!engine.IsLocal)
        {
            guard.Require(suite, caller, PermissionKeys.ManageEngines);
        }
        else if (engine.OwnerId != caller.Id)
        {
            throw DevException.Forbidden("A local engine is managed only by whoever added it.");
        }

        // The last engine that can be a default takes the defaults with it; before that another is named first.
        bool isLast = !engine.IsLocal && data.Engines.All(other => other.IsLocal || other.Id == engine.Id);
        if (!isLast && (data.DefaultEngineId == engine.Id || suite.Products.Any(product => product.DefaultEngineId == engine.Id)))
        {
            throw new DevException("Name another default engine first.");
        }

        if (suite.Changes.Any(change => change.MoveEngineId == engine.Id))
        {
            throw new DevException("A change is being moved to it.");
        }

        // A title job is short and cannot be paused, so it is dropped rather than waited for.
        if (suite.Jobs.Any(job => job.EngineId == engine.Id && job.Kind != JobKind.Title))
        {
            throw new DevException("Work runs on it. Pause that first.");
        }

        foreach (ChangeData change in suite.Changes.Where(change => suite.Jobs.Find(change.TitleJobId)?.EngineId == engine.Id).ToList())
        {
            machine.CancelTitle(suite, change);
        }

        if (data.DefaultEngineId == engine.Id)
        {
            data.DefaultEngineId = null;
        }

        foreach (ProductData product in suite.Products.Where(product => product.DefaultEngineId == engine.Id).ToList())
        {
            product.DefaultEngineId = null;
        }

        data.Engines.Remove(engine);
        data.Ticks.RemoveWhere(cell => cell.EndsWith("|" + PermissionKeys.Engine + engine.Id, StringComparison.Ordinal));
    }
}
