namespace Markwardt.Portal.Dev;

/// <summary>Requests about the viewer's runners and the local engines on them.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="pairing">The registration codes.</param>
/// <param name="runners">The runners.</param>
/// <param name="downloads">The runner packages.</param>
/// <param name="link">Which runners are connected.</param>
/// <param name="asks">Asks runners what only they know.</param>
/// <param name="local">The local engines.</param>
/// <param name="rules">What engines are held to.</param>
/// <param name="limits">The engine limits.</param>
internal sealed class RunnerHandlers(IStore store, IGuard guard, IAccess access, IPairing pairing, IRunnerService runners, IRunnerDownloads downloads, IRunnerLink link, IRunnerAsks asks, ILocalEngines local, IEngineRules rules, IEngineLimits limits) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<GetRunners, RunnersView>((_, caller) => Page(caller));
        rpc.Run<CreatePairing, PairingCode>((_, caller) =>
        {
            string userId = caller.Require().Id;
            return CanRegister(userId) ? new() { Code = pairing.Create(userId) } : throw DevException.Forbidden("Registering a runner takes being a developer of a suite.");
        });
        rpc.Do<RemoveRunner>((request, caller) => runners.Remove(Own(request.RunnerId, caller).Id));
        rpc.Add<SaveLocalEngine, IdResult>(Save);
        rpc.Do<RemoveLocalEngine>((request, caller) => local.Delete(Mine(request.EngineId, caller)));
        rpc.Add<ListLocalModels, ModelList>(Models);
        rpc.Add<LocalEngineAccount, ProviderState>(Account);
        rpc.Do<AddLocalEngine>(Add);
    }

    private bool CanRegister(string userId)
        => store.Suites.Any(suite => access.HasAnywhere(suite, userId, PermissionKeys.AddEngines));

    private RunnerData Own(string runnerId, Caller caller)
        => store.Global.Runners.Find(runnerId) is { IsRemoved: false } own && own.UserId == caller.Require().Id ? own : throw new DevException("Choose one of your runners.");

    private EngineData Mine(string engineId, Caller caller)
        => store.Global.Engines.Find(engineId) is { } own && own.OwnerId == caller.Require().Id ? own : throw DevException.Missing("The engine");

    private List<EngineData> On(string runnerId)
        => [.. store.Global.Engines.Where(engine => engine.ComputerId == runnerId).OrderBy(engine => engine.Name)];

    private RunnersView Page(Caller caller)
    {
        string userId = caller.Require().Id;
        string url = caller.AppUrl.TrimEnd('/');
        string scripts = $"{url}/{DevRoutes.RunnerDownload}";
        return new()
        {
            Runners = [.. store.Global.Runners.Where(runner => runner.UserId == userId && !runner.IsRemoved).OrderBy(runner => runner.Name).Select(View)],
            CanRegister = CanRegister(userId),
            Downloads = [.. downloads.Platforms.Select(platform => new RunnerDownload { Platform = platform, Url = $"{scripts}{platform}" })],
            Command = $"curl -fsSL '{scripts}install.sh' | sh -s -- '{url}'",
            WindowsCommand = $"& ([scriptblock]::Create((irm '{scripts}install.ps1'))) '{url}'",
            Version = downloads.Version("linux"),
        };
    }

    private Runner View(RunnerData runner)
    {
        List<EngineData> engines = On(runner.Id);
        bool isOnline = link.IsOnline(runner.Id);
        return new()
        {
            Id = runner.Id,
            MachineId = runner.MachineId,
            Name = runner.Name,
            Platform = runner.Platform,
            LastSeen = runner.LastSeen,
            IsOnline = isOnline,
            IsIsolationReady = runner.IsIsolationReady,
            IsolationProblem = runner.IsolationProblem,
            Engines = [.. engines.Select(engine => new LocalEngine
            {
                Engine = Info(engine, engines, runner, isOnline),
                Suites = [.. store.Suites.Where(suite => suite.Data.LocalEngines.ContainsKey(engine.Id)).Select(suite => suite.Data.Name).Order()],
            })],
        };
    }

    private EngineInfo Info(EngineData engine, IReadOnlyList<EngineData> siblings, RunnerData runner, bool isOnline)
        => new()
        {
            Id = engine.Id,
            Name = engine.Name,
            Provider = engine.Provider,
            IsLocal = true,
            RunnerName = runner.Name,
            IsOnline = isOnline,
            UsesApiKey = engine.HasKey,
            SignInOf = engine.SignInId is null ? null : siblings.FirstOrDefault(other => other.Id != engine.Id && other.SignInId == engine.SignInId)?.Id,
            Server = engine.Server,
            Models = engine.Models,
            DefaultModel = engine.DefaultModel,
            DefaultEffort = engine.DefaultEffort,
            LimitPercent = engine.LimitPercent,
            LimitTokens = engine.LimitTokens,
            LimitPeriodHours = engine.LimitPeriodHours,
            Usage = limits.Windows(engine),
            CanManage = true,
        };

    private RunnerQuery Query(RunnerData runner, RunnerQueryKind kind, ProviderKind provider)
        => new() { Id = Ids.New(), Kind = kind, Place = runner.Name, Provider = provider };

    private async Task<ModelList> Models(ListLocalModels request, Caller caller, CancellationToken cancellation = default)
    {
        (RunnerQuery query, List<ModelOption> offered) = await store.Run(
            () =>
            {
                RunnerData runner = Own(request.RunnerId, caller);
                EngineData? engine = request.EngineId is null ? null : Mine(request.EngineId, caller);
                string? signIn = request.SignInOf is { Length: > 0 } other ? rules.SignInOf(On(runner.Id), other, request.Provider)
                    : engine?.Provider == request.Provider ? engine.SignInId : null;
                return (Query(runner, RunnerQueryKind.Models, request.Provider) with { EngineId = engine?.Id, SignInId = signIn, ApiKey = request.ApiKey, Server = request.Server }, engine?.Offered ?? []);
            },
            cancellation);
        ReportAnswer answer = await asks.Ask(request.RunnerId, query, cancellation);
        ModelList list = answer.Models ?? new() { Problem = answer.Problem };
        if (list.Models.Count > 0 && request.EngineId is { } id)
        {
            await store.Run(
                () =>
                {
                    if (store.Global.Engines.Find(id) is { } engine && engine.Provider == request.Provider)
                    {
                        engine.Offered = [.. list.Models];
                    }
                },
                cancellation);
        }

        // While the runner is away, what was last read can still be chosen from.
        return list.Models.Count == 0 && offered.Count > 0 && !link.IsOnline(request.RunnerId) ? new() { Models = offered } : list;
    }

    private async Task<IdResult> Save(SaveLocalEngine request, Caller caller, CancellationToken cancellation = default)
    {
        EngineInfo info = request.Engine;
        (RunnerQuery Ask, List<ModelOption> Offered, bool AsksProvider) before = await store.Run(
            () =>
            {
                RunnerData runner = Own(request.RunnerId, caller);
                EngineData? engine = Saving(info, runner, caller);
                ProviderKind provider = engine?.Provider ?? info.Provider;
                string? signIn = info.SignInOf is { Length: > 0 } other ? rules.SignInOf(On(runner.Id), other, provider) : engine?.SignInId;
                return (Query(runner, RunnerQueryKind.Models, provider) with { EngineId = engine?.Id, SignInId = signIn, ApiKey = info.ApiKey, Server = info.Server }, engine?.Offered ?? [], rules.AsksProvider(engine, info));
            },
            cancellation);

        ModelList offered = new();
        if (before.AsksProvider)
        {
            offered = link.IsOnline(request.RunnerId)
                ? (await asks.Ask(request.RunnerId, before.Ask, cancellation)) is { Models: { } read } ? read : new() { Problem = $"The models could not be read on {before.Ask.Place}." }
                : new() { Models = before.Offered, Problem = $"{before.Ask.Place} is not online." };
        }

        (string id, RunnerQuery? key) = await store.Run(() => Save(request, caller, offered), cancellation);
        if (key is not null)
        {
            // The key is kept by the runner alone, so it has to be there to take it.
            ReportAnswer answer = await asks.Ask(request.RunnerId, key, cancellation);
            if (answer.Problem is { } problem)
            {
                throw new DevException($"The key was not saved. {problem}");
            }

            await store.Run(
                () =>
                {
                    if (store.Global.Engines.Find(id) is { } engine)
                    {
                        engine.HasKey = key.ApiKey!.Length > 0;
                        rules.SignIn(engine, On(request.RunnerId), info.SignInOf, false);
                    }
                },
                cancellation);
        }

        return new() { Id = id };
    }

    private EngineData? Saving(EngineInfo info, RunnerData runner, Caller caller)
    {
        if (info.Id.Length == 0)
        {
            if (!CanRegister(caller.Require().Id))
            {
                throw DevException.Forbidden("A local engine takes being a developer of a suite.");
            }

            return runner.IsIsolationReady ? null : throw new DevException($"Set up isolation on {runner.Name} first. {runner.IsolationProblem}".Trim());
        }

        EngineData engine = Mine(info.Id, caller);
        return engine.ComputerId == runner.Id ? engine : throw new DevException("It is on another runner.");
    }

    private (string Id, RunnerQuery? Key) Save(SaveLocalEngine request, Caller caller, ModelList offered)
    {
        RunnerData runner = Own(request.RunnerId, caller);
        EngineInfo info = request.Engine;
        EngineData? saved = Saving(info, runner, caller);
        bool isNew = saved is null;
        EngineData engine = saved is null
            ? new() { Id = Ids.New(), IsLocal = true, OwnerId = caller.Require().Id, ComputerId = runner.Id, Provider = info.Provider }
            : saved.Provider == info.Provider ? saved : throw new DevException("The provider of an engine cannot be changed. Add another engine.");

        // An empty key removes the one kept; where there is none, there is nothing to tell the runner.
        bool changesKey = info.ApiKey is { } given && (given.Trim().Length > 0 || engine.HasKey);
        if (changesKey && !link.IsOnline(runner.Id))
        {
            throw new DevException($"Turn the runner on {runner.Name} on to change the key.");
        }

        bool signedIn = !isNew && rules.SignsIn(engine);
        string? had = engine.SignInId;
        rules.Apply(engine, saved is null ? null : saved with { Models = [.. saved.Models] }, info, offered);
        if (offered.Models.Count > 0)
        {
            engine.Offered = [.. offered.Models];
        }

        if (isNew)
        {
            store.Global.Engines.Add(engine);
        }

        RunnerQuery? key = null;
        if (changesKey)
        {
            key = Query(runner, RunnerQueryKind.Key, engine.Provider) with { EngineId = engine.Id, ApiKey = info.ApiKey!.Trim() };
        }
        else
        {
            rules.SignIn(engine, On(runner.Id), info.SignInOf, signedIn);
            if (had is not null && had != engine.SignInId && !On(runner.Id).Any(other => other.SignInId == had))
            {
                Tell(runner.Id, RunnerJobKind.Forget, engine.Provider, null, had);
            }
        }

        if (isNew)
        {
            // The runner gets the provider's tool once an engine needs it.
            Tell(runner.Id, RunnerJobKind.Install, engine.Provider, engine.Id, null);
        }

        return (engine.Id, key);
    }

    private void Tell(string runnerId, RunnerJobKind kind, ProviderKind provider, string? engineId, string? signIn)
        => link.Queue(new()
        {
            Id = Ids.New(),
            ComputerId = runnerId,
            Job = new() { Id = Ids.New(), Kind = kind, SuiteId = "", ProductId = "", ProductFolder = "", CopyKey = "", Provider = provider.ToString().ToLowerInvariant(), EngineId = engineId, SignInId = signIn },
        });

    private async Task<ProviderState> Account(LocalEngineAccount request, Caller caller, CancellationToken cancellation = default)
    {
        (string runnerId, RunnerQuery query) = await store.Run(
            () =>
            {
                EngineData engine = Mine(request.EngineId, caller);
                RunnerData runner = Own(engine.ComputerId!, caller);
                if (!rules.SignsIn(engine) || request.Action is ProviderAction.Install or ProviderAction.Forget)
                {
                    throw new DevException("That engine does not sign in.");
                }

                return (runner.Id, Query(runner, RunnerQueryKind.Account, engine.Provider) with { EngineId = engine.Id, SignInId = engine.SignInId, Action = request.Action, Code = request.Code });
            },
            cancellation);
        ReportAnswer answer = await asks.Ask(runnerId, query, cancellation);
        return answer.Account ?? throw new DevException(answer.Problem ?? "The runner could not say.");
    }

    private void Add(AddLocalEngine request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Active(suite);
        EngineData engine = Mine(request.EngineId, caller);
        if (suite.Data.IsLocalOff)
        {
            throw new DevException("This suite does not allow local engines.");
        }

        if (!access.HasAnywhere(suite, engine.OwnerId, PermissionKeys.AddEngines))
        {
            throw DevException.Forbidden("Adding a local engine takes being a developer here.");
        }

        suite.Data.LocalEngines[engine.Id] = request.IsShared;
    }
}
