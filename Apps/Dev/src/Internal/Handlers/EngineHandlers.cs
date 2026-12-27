namespace Markwardt.Portal.Dev;

/// <summary>Requests about engines.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="views">The views.</param>
/// <param name="people">The users.</param>
/// <param name="worker">The worker.</param>
internal sealed class EngineHandlers(IStore store, IGuard guard, IAccess access, IEngineLimits limits, IViews views, IPeople people, IWorkerClient worker) : IHandlers
{
    private readonly string[] signInHelp =
    [
        "Claude: on the server, as the user the portal runs as, run claude and sign in with /login.",
        "Codex: on the server, as that user, run codex login.",
        "For a local engine, sign in the same way on your own computer, or give an API key.",
    ];

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<GetEngines, EnginesView>(Engines);
        rpc.Run<SaveEngine, IdResult>(Save);
        rpc.Do<RemoveEngine>(Remove);
        rpc.Do<SaveSuiteDefaults>((request, caller) =>
        {
            SuiteState suite = guard.Suite(request.SuiteId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageEngines);
            if (!suite.Data.Engines.Any(engine => engine.Id == request.Defaults.EngineId && !engine.IsLocal))
            {
                throw new DevException("A suite needs one of the server's engines as its default.");
            }

            suite.Data.DefaultEngineId = request.Defaults.EngineId;
            suite.Data.DefaultModel = request.Defaults.Model;
            suite.Data.DefaultEffort = request.Defaults.Effort;
        });
        rpc.Add<ListModels, ModelList>(async (request, caller, cancellation) =>
        {
            await store.Run(
                () =>
                {
                    SuiteState suite = guard.Suite(request.SuiteId, caller);

                    // An address is one the server will call, so only those who manage its engines name one.
                    if (request.Server is not null || !access.Has(suite.Data, caller.Id, PermissionKeys.AddEngines))
                    {
                        guard.Require(suite, caller, PermissionKeys.ManageEngines);
                    }
                },
                cancellation);
            return await worker.Send(new ListProviderModels { Provider = request.Provider, Server = request.Server }, cancellation);
        });
    }

    private async Task<EnginesView> Engines(GetEngines request, Caller caller, CancellationToken cancellation = default)
    {
        List<(string Id, GetUsage Request)> ask = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                return suite.Data.Engines
                    .Where(engine => !engine.IsLocal && engine.ApiKey is null && engine.Provider is ProviderKind.Claude or ProviderKind.Codex
                        && (access.MayUse(suite.Data, caller.Id, engine) || access.Has(suite.Data, caller.Id, PermissionKeys.ManageEngines)))
                    .Select(engine => (engine.Id, new GetUsage { Engine = new() { EngineId = engine.Id, Provider = engine.Provider } }))
                    .ToList();
            },
            cancellation);
        Dictionary<string, IReadOnlyList<UsageWindow>> usage = [];
        using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            limit.CancelAfter(TimeSpan.FromSeconds(5));
            foreach ((string id, GetUsage next) in ask)
            {
                try
                {
                    usage[id] = (await worker.Send(next, limit.Token)).Windows;
                }
                catch (Exception exception) when (exception is DevException or OperationCanceledException && !cancellation.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        return await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                foreach ((string id, IReadOnlyList<UsageWindow> windows) in usage)
                {
                    if (suite.Data.Engines.FirstOrDefault(engine => engine.Id == id) is { } engine)
                    {
                        limits.Record(engine, 0, windows);
                    }
                }

                return Page(suite, caller);
            },
            cancellation);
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
                        LimitPercent = engine.LimitPercent,
                        LimitTokens = engine.LimitTokens,
                        LimitPeriodHours = engine.LimitPeriodHours,
                        Usage = seesUsage ? limits.Windows(engine) : [],
                        CanManage = canManage,
                    };
                })],
            Defaults = new() { EngineId = data.DefaultEngineId, Model = data.DefaultModel, Effort = data.DefaultEffort },
            CanManage = manages,
            CanAddLocal = access.Has(data, userId, PermissionKeys.AddEngines),
            Computers = [.. store.Global.Computers.Where(computer => computer.UserId == userId && computer.IsIsolationReady).Select(views.Computer)],
            SignInHelp = signInHelp,
        };
    }

    private IdResult Save(SaveEngine request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        PortalUser user = caller.Require();
        EngineInfo info = request.Engine;
        EngineData? engine = data.Engines.FirstOrDefault(item => item.Id == info.Id);
        if (info.Id.Length > 0 && engine is null)
        {
            throw DevException.Missing("The engine");
        }

        bool isLocal = engine?.IsLocal ?? info.IsLocal;
        if (isLocal && engine is not null && engine.OwnerId != user.Id)
        {
            throw DevException.Forbidden("A local engine is managed only by whoever added it.");
        }

        if (isLocal && engine is null)
        {
            guard.Require(suite, caller, PermissionKeys.AddEngines);
        }
        else if (!isLocal)
        {
            guard.Require(suite, caller, PermissionKeys.ManageEngines);
        }

        guard.Active(suite);
        string name = info.Name.Trim();
        if (name.Length is 0 or > 40 || info.LimitPercent is <= 0 or > 100 || info.LimitTokens <= 0 || info.LimitPeriodHours is < 0 or > 24 * 31
            || info.Models.Any(model => string.IsNullOrWhiteSpace(model.Name)))
        {
            throw new DevException("An engine needs a name of up to 40 characters, named models, and limits above zero.");
        }

        if (isLocal && engine?.ComputerId != info.ComputerId)
        {
            ComputerData computer = store.Global.Computers.Find(info.ComputerId) is { } own && own.UserId == user.Id ? own : throw new DevException("Choose one of your computers.");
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

        engine.Name = name;
        engine.ComputerId = isLocal ? info.ComputerId : null;
        engine.ApiKey = info.ApiKey is null ? engine.ApiKey : info.ApiKey.Length == 0 ? null : info.ApiKey.Trim();
        engine.Server = string.IsNullOrWhiteSpace(info.Server) ? null : info.Server.Trim();
        engine.Models = [.. info.Models];
        engine.LimitPercent = info.LimitPercent;
        engine.LimitTokens = info.LimitTokens;
        engine.LimitPeriodHours = info.LimitPeriodHours > 0 ? info.LimitPeriodHours : 24;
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

        if (data.DefaultEngineId == engine.Id || suite.Products.Any(product => product.DefaultEngineId == engine.Id))
        {
            throw new DevException("Name another default engine first.");
        }

        if (suite.Changes.Any(change => change.MoveEngineId == engine.Id))
        {
            throw new DevException("A change is being moved to it.");
        }

        if (suite.Jobs.Any(job => job.EngineId == engine.Id))
        {
            throw new DevException("Work runs on it. Pause that first.");
        }

        data.Engines.Remove(engine);
        data.Ticks.RemoveWhere(cell => cell.EndsWith("|" + PermissionKeys.Engine + engine.Id, StringComparison.Ordinal));
    }
}
