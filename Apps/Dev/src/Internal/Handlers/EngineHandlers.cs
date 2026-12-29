namespace Markwardt.Portal.Dev;

/// <summary>Requests about engines.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="people">The users.</param>
/// <param name="worker">The worker.</param>
/// <param name="asks">Asks runners what only they know.</param>
/// <param name="machine">Ends the title jobs of a removed engine.</param>
/// <param name="briefs">The engines of changes.</param>
/// <param name="engines">The suites' engines.</param>
/// <param name="rules">What engines are held to.</param>
/// <param name="local">The local engines.</param>
/// <param name="views">What changes show of usage.</param>
/// <param name="time">The clock.</param>
internal sealed class EngineHandlers(IStore store, IGuard guard, IAccess access, IEngineLimits limits, IPeople people, IWorkerClient worker, IRunnerAsks asks, IChangeMachine machine, IBriefs briefs, IEngines engines, IEngineRules rules, ILocalEngines local, IViews views, TimeProvider time) : IHandlers
{
    // Each reading costs a little of the subscription it reads.
    private readonly ConcurrentDictionary<string, DateTimeOffset> readings = new();

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        // Answered with what was last read: asking the providers takes long, and each engine's page asks on its own.
        rpc.Run<GetEngines, EnginesView>((request, caller) => Page(guard.Suite(request.SuiteId, caller), caller));
        rpc.Add<ReadEngineUsage, Done>(ReadUsage);
        rpc.Add<ReadSuiteEngineUsage, Done>(ReadSuiteUsage);
        rpc.Add<SaveEngine, IdResult>(Save);
        rpc.Do<RemoveEngine>(Remove);
        rpc.Do<SaveSuiteDefaults>((request, caller) =>
        {
            SuiteState suite = guard.Suite(request.SuiteId, caller);
            guard.Require(suite, caller, PermissionKeys.ManageEngines);
            if (!suite.Data.Engines.Any(engine => engine.Id == request.EngineId))
            {
                throw new DevException("A suite needs one of the server's engines as its default.");
            }

            suite.Data.DefaultEngineId = request.EngineId;
        });
        rpc.Add<ListModels, ModelList>(Models);
        rpc.Add<EngineAccount, ProviderState>(Account);
    }

    private async Task<ProviderState> Account(EngineAccount request, Caller caller, CancellationToken cancellation = default)
    {
        RunProviderAction step = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                EngineData engine = suite.Data.Engines.FirstOrDefault(item => item.Id == request.EngineId) ?? throw DevException.Missing("The engine");
                guard.Require(suite, caller, PermissionKeys.ManageEngines);
                if (!rules.SignsIn(engine) || request.Action is ProviderAction.Install or ProviderAction.Forget)
                {
                    throw new DevException("That engine does not sign in here.");
                }

                // The server's own sign-in is shared by every suite with an engine from before engines had their own.
                if (engine.SignInId is null && request.Action != ProviderAction.Check && !caller.Require().Can("settings"))
                {
                    throw DevException.Forbidden("This engine uses the server's own sign-in. Give it one of its own.");
                }

                return new RunProviderAction { Action = request.Action, Provider = engine.Provider, SignIn = engine.SignInId, Code = request.Code };
            },
            cancellation);
        ProviderList list = await worker.Send(step, cancellation);
        return list.Providers.First(state => state.Provider == step.Provider);
    }

    private async Task<ModelList> Models(ListModels request, Caller caller, CancellationToken cancellation = default)
    {
        ListProviderModels ask = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                EngineData? engine = suite.Data.Engines.FirstOrDefault(item => item.Id == request.EngineId);
                if (engine is not null)
                {
                    guard.Require(suite, caller, PermissionKeys.ManageEngines);
                }

                // An address is one the server will call, so only those who manage its engines name one.
                if (request.Server is not null || !access.Has(suite.Data, caller.Id, PermissionKeys.AddEngines))
                {
                    guard.Require(suite, caller, PermissionKeys.ManageEngines);
                }

                string? account = request.SignInOf is { Length: > 0 } other ? rules.SignInOf(suite.Data.Engines, other, request.Provider)
                    : engine?.Provider == request.Provider ? engine.SignInId : null;

                // A saved key only goes where its engine runs.
                return new ListProviderModels { Provider = request.Provider, ApiKey = Key(engine?.Provider == request.Provider ? engine : null, request.ApiKey), SignIn = account, Server = request.Server };
            },
            cancellation);
        return await worker.Send(ask, cancellation);
    }

    private async Task<Done> ReadUsage(ReadEngineUsage request, Caller caller, CancellationToken cancellation = default)
    {
        (string SuiteId, (EngineData Engine, string? Place) Ask)? due = await store.Run<(string, (EngineData, string?))?>(
            () =>
            {
                ChangeRef item = guard.Change(request.ChangeId, caller);
                if (caller.Id is null || views.Usage(item, caller.Id) is null || briefs.EngineOf(item.Suite, item.Change) is not { } engine
                    || !HasSubscription(engine) || IsJustRead(engine))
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

        await Read(reading.SuiteId, reading.Ask, cancellation);
        return new();
    }

    private async Task<Done> ReadSuiteUsage(ReadSuiteEngineUsage request, Caller caller, CancellationToken cancellation = default)
    {
        (EngineData Engine, string? Place)? due = await store.Run<(EngineData, string?)?>(
            () =>
            {
                SuiteState suite = guard.Suite(request.SuiteId, caller);
                EngineData engine = engines.Find(suite, request.EngineId) ?? throw DevException.Missing("The engine");
                return MayRead(suite.Data, caller.Require().Id, engine) && !IsJustRead(engine) ? Ask(engine) : null;
            },
            cancellation);
        return due is not { } ask || await Read(request.SuiteId, ask, cancellation) ? new() : throw new DevException("The usage could not be read.");
    }

    // Only a subscription can be asked, without work, how much of it is used; a local one only while its runner is there.
    private bool HasSubscription(EngineData engine)
        => rules.SignsIn(engine) && (!engine.IsLocal || engines.IsReady(engine));

    private bool MayRead(SuiteData data, string userId, EngineData engine)
        => HasSubscription(engine) && (engine.OwnerId == userId || access.MayUse(data, userId, engine) || (!engine.IsLocal && access.Has(data, userId, PermissionKeys.ManageEngines)));

    private bool IsJustRead(EngineData engine)
        => readings.TryGetValue(engine.Id, out DateTimeOffset last) && time.GetUtcNow() < last.AddMinutes(1);

    private (EngineData Engine, string? Place) Ask(EngineData engine)
        => (engine with { }, engine.IsLocal ? store.Global.Runners.Find(engine.ComputerId)?.Name : null);

    // Nobody waits on this to see a page, so the provider is given long.
    private async Task<bool> Read(string suiteId, (EngineData Engine, string? Place) ask, CancellationToken cancellation = default)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        EngineData engine = ask.Engine;
        IReadOnlyList<UsageWindow> windows;

        // Noted before the answer, so that others do not ask meanwhile.
        readings[engine.Id] = time.GetUtcNow();
        try
        {
            if (engine.IsLocal)
            {
                ReportAnswer answer = await asks.Ask(engine.ComputerId!, new() { Id = Ids.New(), Kind = RunnerQueryKind.Usage, Place = ask.Place ?? "", Provider = engine.Provider, EngineId = engine.Id, SignInId = engine.SignInId }, limit.Token);
                if (answer.Problem is not null)
                {
                    return false;
                }

                windows = answer.Usage;
            }
            else
            {
                windows = (await worker.Send(new GetUsage { Engine = new() { EngineId = engine.Id, Provider = engine.Provider, SignIn = engine.SignInId } }, limit.Token)).Windows;
            }
        }
        catch (Exception exception) when (exception is DevException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return false;
        }

        await store.Run(
            () =>
            {
                if (store.Suite(suiteId) is { } suite && engines.Find(suite, engine.Id) is { } read)
                {
                    limits.Record(read, 0, windows);
                }
            },
            cancellation);
        return true;
    }

    private EnginesView Page(SuiteState suite, Caller caller)
    {
        SuiteData data = suite.Data;
        string userId = caller.Require().Id;
        bool manages = access.Has(data, userId, PermissionKeys.ManageEngines);
        bool isMember = access.IsMember(data, userId);
        bool canAdd = !data.IsLocalOff && access.HasAnywhere(suite, userId, PermissionKeys.AddEngines);
        return new()
        {
            Engines = [.. engines.Of(suite)
                .Where(engine => engine.IsLocal ? engine.OwnerId == userId || isMember || manages : isMember || manages || access.MayUse(data, userId, engine))
                .Select(engine => Info(data, engine, userId, manages))],
            DefaultEngineId = data.DefaultEngineId,
            CanManage = manages,
            CanAddLocal = canAdd,
            IsLocalOn = !data.IsLocalOff,
            Addable = !canAdd ? [] : [.. store.Global.Engines
                .Where(engine => engine.OwnerId == userId && !data.LocalEngines.ContainsKey(engine.Id))
                .OrderBy(engine => engine.Name)
                .Select(engine => new LocalChoice { Id = engine.Id, Name = engine.Name, Provider = engine.Provider, Runner = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "" })],
        };
    }

    private EngineInfo Info(SuiteData data, EngineData engine, string userId, bool manages)
    {
        bool isOwn = engine.IsLocal && engine.OwnerId == userId;
        bool canManage = !engine.IsLocal && manages;
        bool seesUsage = canManage || isOwn || access.MayUse(data, userId, engine);
        return new()
        {
            Id = engine.Id,
            Name = engine.Name,
            Provider = engine.Provider,
            IsLocal = engine.IsLocal,
            IsShared = engine.IsLocal && data.LocalEngines[engine.Id],
            Owner = engine.OwnerId is null ? null : people.Person(engine.OwnerId),
            RunnerName = engine.IsLocal ? store.Global.Runners.Find(engine.ComputerId)?.Name : null,
            IsOnline = engine.IsLocal && engines.IsReady(engine),
            UsesApiKey = engine.ApiKey is not null || engine.HasKey || engine.NeedsKey,
            NeedsKey = engine.NeedsKey,
            SignInOf = engine.IsLocal || engine.SignInId is null ? null : data.Engines.FirstOrDefault(other => other.Id != engine.Id && other.SignInId == engine.SignInId)?.Id,
            UsesServerSignIn = !engine.IsLocal && engine.SignInId is null && rules.SignsIn(engine),
            Server = canManage || isOwn ? engine.Server : null,
            Models = engine.Models,
            DefaultModel = engine.DefaultModel,
            DefaultEffort = engine.DefaultEffort,
            LimitPercent = engine.LimitPercent,
            LimitTokens = engine.LimitTokens,
            LimitPeriodHours = engine.LimitPeriodHours,
            Usage = seesUsage ? limits.Windows(engine) : [],
            CanManage = canManage,
            CanRemove = engine.IsLocal && (isOwn || manages),
            ReadsUsage = MayRead(data, userId, engine),
        };
    }

    private async Task<IdResult> Save(SaveEngine request, Caller caller, CancellationToken cancellation = default)
    {
        ListProviderModels? ask = await store.Run(() => Unchecked(request, caller), cancellation);
        ModelList offered = ask is null ? new() : await worker.Send(ask, cancellation);
        return await store.Run(() => Save(request, caller, offered), cancellation);
    }

    // What to ask the provider before an engine is saved: nothing unless a model of Claude or Codex, or one of its efforts, is new.
    private ListProviderModels? Unchecked(SaveEngine request, Caller caller)
    {
        (SuiteState suite, EngineData? engine) = Saving(request, caller);
        if (!rules.AsksProvider(engine, request.Engine))
        {
            return null;
        }

        ProviderKind provider = engine?.Provider ?? request.Engine.Provider;
        string? signIn = request.Engine.SignInOf is { Length: > 0 } other ? rules.SignInOf(suite.Data.Engines, other, provider) : engine?.SignInId;
        return new() { Provider = provider, ApiKey = Key(engine, request.Engine.ApiKey), SignIn = signIn };
    }

    private (SuiteState Suite, EngineData? Engine) Saving(SaveEngine request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageEngines);
        EngineData? engine = suite.Data.Engines.FirstOrDefault(item => item.Id == request.Engine.Id);
        return request.Engine.Id.Length > 0 && engine is null ? throw DevException.Missing("The engine") : (suite, engine);
    }

    // A given key replaces the saved one, an empty one removes it, and none keeps it.
    private string? Key(EngineData? engine, string? given)
        => given is null ? engine?.ApiKey : given.Trim().Length == 0 ? null : given.Trim();

    private IdResult Save(SaveEngine request, Caller caller, ModelList offered)
    {
        (SuiteState suite, EngineData? saved) = Saving(request, caller);
        SuiteData data = suite.Data;
        EngineInfo info = request.Engine;
        guard.Active(suite);
        bool isNew = saved is null;
        EngineData engine = saved is null
            ? new() { Id = Ids.New(), Provider = info.Provider }
            : saved.Provider == info.Provider ? saved : throw new DevException("The provider of an engine cannot be changed. Add another engine.");

        bool signedIn = !isNew && rules.SignsIn(engine);
        string? had = engine.SignInId;
        rules.Apply(engine, saved is null ? null : saved with { Models = [.. saved.Models] }, info, offered);
        if (isNew)
        {
            data.Engines.Add(engine);
        }

        engine.ApiKey = Key(engine, info.ApiKey);
        engine.NeedsKey &= info.ApiKey is null;
        rules.SignIn(engine, data.Engines, info.SignInOf, signedIn);
        if (had != engine.SignInId)
        {
            engines.DropSignIn(had);
        }

        // The module's own work needs a default, so the first engine that can be one is.
        data.DefaultEngineId ??= engine.Id;
        return new() { Id = engine.Id };
    }

    private void Remove(RemoveEngine request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        SuiteData data = suite.Data;
        if (data.LocalEngines.ContainsKey(request.EngineId))
        {
            // Whoever's it is can take it out, and so can who manages the suite's engines.
            if (store.Global.Engines.Find(request.EngineId)?.OwnerId != caller.Require().Id)
            {
                guard.Require(suite, caller, PermissionKeys.ManageEngines);
            }

            local.Leave(suite, request.EngineId);
            return;
        }

        EngineData engine = data.Engines.FirstOrDefault(item => item.Id == request.EngineId) ?? throw DevException.Missing("The engine");
        guard.Require(suite, caller, PermissionKeys.ManageEngines);

        // The last engine that can be a default takes the defaults with it; before that another is named first.
        bool isLast = data.Engines.All(other => other.Id == engine.Id);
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
        engines.DropSignIn(engine.SignInId);
    }
}
