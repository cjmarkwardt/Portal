namespace Markwardt.Portal.Dev;

/// <summary>Requests about the viewer's engines and image engines, which are on their runners.</summary>
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="link">Which runners are connected.</param>
/// <param name="asks">Asks runners what only they know.</param>
/// <param name="removals">Removes engines.</param>
/// <param name="rules">What engines are held to.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="engines">The engines.</param>
/// <param name="time">The clock.</param>
internal sealed class EngineHandlers(IStore store, IAccess access, IRunnerLink link, IRunnerAsks asks, IRemovals removals, IEngineRules rules, IEngineLimits limits, IEngines engines, TimeProvider time) : IHandlers
{
    // When each was last read, as a page may ask often.
    private readonly ConcurrentDictionary<string, DateTimeOffset> readings = new();

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<SaveEngine, IdResult>(Save);
        rpc.Do<RemoveEngine>((request, caller) => removals.Delete(Mine(request.EngineId, caller)));
        rpc.Add<ListEngineModels, ModelList>(Models);
        rpc.Add<ListEngineConnectors, ConnectorList>(Connectors);
        rpc.Add<EngineAccount, ProviderState>(Account);
        rpc.Add<ReadEngineUsage, Done>(ReadUsage);
        rpc.Add<SaveImageEngine, IdResult>(SaveImages);
        rpc.Do<RemoveImageEngine>((request, caller) => removals.Delete(MineImages(request.ImageEngineId, caller)));
        rpc.Add<ListImageModels, ModelList>(ImageModels);
    }

    private RunnerData Own(string runnerId, Caller caller)
        => store.Global.Runners.Find(runnerId) is { IsRemoved: false } own && own.UserId == caller.Require().Id ? own : throw new DevException("Choose one of your runners.");

    private EngineData Mine(string engineId, Caller caller)
        => store.Global.Engines.Find(engineId) is { } own && own.OwnerId == caller.Require().Id ? own : throw DevException.Missing("The text engine");

    private ImageEngineData MineImages(string engineId, Caller caller)
        => store.Global.ImageEngines.Find(engineId) is { } own && own.OwnerId == caller.Require().Id ? own : throw DevException.Missing("The image engine");

    private List<EngineData> On(string runnerId)
        => [.. store.Global.Engines.Where(engine => engine.ComputerId == runnerId)];

    private void RequireDeveloper(Caller caller)
    {
        if (!store.Suites.Any(suite => access.HasAnywhere(suite, caller.Require().Id, PermissionKeys.Develop)))
        {
            throw DevException.Forbidden("A text engine takes being a developer of a suite.");
        }
    }

    private RunnerQuery Query(RunnerData runner, RunnerQueryKind kind, ProviderKind provider)
        => new() { Id = Ids.New(), Kind = kind, Place = runner.Name, Provider = provider };

    private void Tell(string runnerId, RunnerJobKind kind, ProviderKind provider, string? engineId, string? signIn)
    {
        string id = Ids.New();
        link.Queue(new()
        {
            Id = id,
            ComputerId = runnerId,
            Job = new() { Id = id, Kind = kind, SuiteId = "", ProductId = "", ProductFolder = "", CopyKey = "", Provider = provider.ToString().ToLowerInvariant(), EngineId = engineId, SignInId = signIn },
        });
    }

    private async Task<IdResult> Save(SaveEngine request, Caller caller, CancellationToken cancellation = default)
    {
        EngineInfo info = request.Engine;
        (string id, RunnerQuery? key) = await store.Run(() => Saved(request, caller), cancellation);
        if (key is null)
        {
            return new() { Id = id };
        }

        // The key is kept by the runner alone, so it has to be there to take it.
        ReportAnswer answer = await asks.Ask(request.RunnerId, key, cancellation: cancellation);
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
                    engine.IsUnready = false;
                    rules.SignIn(engine, On(request.RunnerId), info.SignInOf, false);
                    engine.Connectors = rules.HasConnectors(engine) ? engine.Connectors : [];
                }
            },
            cancellation);
        return new() { Id = id };
    }

    private (string Id, RunnerQuery? Key) Saved(SaveEngine request, Caller caller)
    {
        RunnerData runner = Own(request.RunnerId, caller);
        EngineInfo info = request.Engine;
        EngineData? saved = info.Id.Length == 0 ? null : Mine(info.Id, caller);
        if (saved is null)
        {
            RequireDeveloper(caller);
            if (!runner.IsIsolationReady)
            {
                throw new DevException($"Set up isolation on {runner.Name} first. {runner.IsolationProblem}".Trim());
            }

            if (!link.IsOnline(runner.Id))
            {
                throw new DevException($"Turn the runner on {runner.Name} on to add a text engine.");
            }
        }
        else if (saved.ComputerId != runner.Id)
        {
            throw new DevException("It is on another runner.");
        }
        else if (saved.Provider != info.Provider)
        {
            throw new DevException("The provider of a text engine cannot be changed. Add another one.");
        }

        EngineData engine = saved ?? new() { Id = Ids.New(), OwnerId = caller.Require().Id, ComputerId = runner.Id, Provider = info.Provider };

        // An empty key removes the one kept; where there is none, there is nothing to tell the runner.
        bool changesKey = info.ApiKey is { } given && (given.Trim().Length > 0 || engine.HasKey);
        if (changesKey && !link.IsOnline(runner.Id))
        {
            throw new DevException($"Turn the runner on {runner.Name} on to change the key.");
        }

        bool signedIn = saved is not null && rules.SignsIn(engine);
        string? had = engine.SignInId;

        // Changed only as a whole, so that a refused one is left as it was.
        EngineData changed = engine with { };
        rules.Apply(changed, info);
        if (changed.Server is null && !rules.IsListed(changed.Provider))
        {
            throw new DevException("A local model needs the address of its server.");
        }

        rules.Apply(engine, info);
        if (saved is null)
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

            // They are of the account it had, and another's are turned on anew.
            engine.Connectors = had == engine.SignInId ? engine.Connectors : [];
            if (had is not null && had != engine.SignInId && !On(runner.Id).Any(other => other.SignInId == had))
            {
                Tell(runner.Id, RunnerJobKind.Forget, engine.Provider, null, had);
            }
        }

        if (saved is null)
        {
            // The runner gets the provider's tool once an engine needs it.
            Tell(runner.Id, RunnerJobKind.Install, engine.Provider, engine.Id, null);
        }
        else
        {
            store.Defer(_ =>
            {
                link.Signal(runner.Id);
                return Task.CompletedTask;
            });
        }

        return (engine.Id, key);
    }

    private async Task<ModelList> Models(ListEngineModels request, Caller caller, CancellationToken cancellation = default)
    {
        (RunnerQuery query, List<ModelOption> offered) = await store.Run(
            () =>
            {
                RunnerData runner = Own(request.RunnerId, caller);
                EngineData? engine = request.EngineId is null ? null : Mine(request.EngineId, caller);
                string? signIn = request.SignInOf is { Length: > 0 } other ? rules.SignInOf(On(runner.Id), other, request.Provider)
                    : engine?.Provider == request.Provider ? engine.SignInId : null;
                return (Query(runner, RunnerQueryKind.Models, request.Provider) with { EngineId = engine?.Id, SignInId = signIn, ApiKey = request.ApiKey, Address = engine?.Provider == request.Provider ? engine.Address : null, Server = request.Server ?? engine?.Server }, engine?.Offered ?? []);
            },
            cancellation);
        ReportAnswer answer = await asks.Ask(request.RunnerId, query, cancellation: cancellation);
        ModelList list = answer.Models ?? new() { Problem = answer.Problem };
        if (list.Models.Count > 0 && request.EngineId is { } id)
        {
            await store.Run(
                () =>
                {
                    if (store.Global.Engines.Find(id) is { } engine && engine.Provider == request.Provider)
                    {
                        engine.Offered = [.. list.Models];
                        engine.General = new(list.General);
                    }
                },
                cancellation);
        }

        // While the runner is away, what was last read can still be chosen from.
        return list.Models.Count == 0 && offered.Count > 0 && !link.IsOnline(request.RunnerId) ? new() { Models = offered } : list;
    }

    private async Task<ConnectorList> Connectors(ListEngineConnectors request, Caller caller, CancellationToken cancellation = default)
    {
        (string runnerId, RunnerQuery query) = await store.Run(
            () =>
            {
                EngineData engine = Mine(request.EngineId, caller);
                RunnerData runner = Own(engine.ComputerId!, caller);
                return rules.HasConnectors(engine)
                    ? (runner.Id, Query(runner, RunnerQueryKind.Connectors, engine.Provider) with { EngineId = engine.Id, SignInId = engine.SignInId })
                    : throw new DevException("Connectors take a Claude or Codex engine that logs in.");
            },
            cancellation);
        ReportAnswer answer = await asks.Ask(runnerId, query, cancellation: cancellation);
        return answer.Connectors ?? new() { Problem = answer.Problem };
    }

    private async Task<ProviderState> Account(EngineAccount request, Caller caller, CancellationToken cancellation = default)
    {
        (string runnerId, RunnerQuery query) = await store.Run(
            () =>
            {
                EngineData engine = Mine(request.EngineId, caller);
                RunnerData runner = Own(engine.ComputerId!, caller);
                if (request.Action == ProviderAction.Forget || (!rules.SignsIn(engine) && request.Action is not (ProviderAction.Check or ProviderAction.Install)))
                {
                    throw new DevException("That text engine does not log in.");
                }

                return (runner.Id, Query(runner, RunnerQueryKind.Account, engine.Provider) with { EngineId = engine.Id, SignInId = rules.SignsIn(engine) ? engine.SignInId : null, Action = request.Action, Code = request.Code });
            },
            cancellation);
        ReportAnswer answer = await asks.Ask(runnerId, query, cancellation: cancellation);
        ProviderState state = answer.Account ?? throw new DevException(answer.Problem ?? "The runner could not say.");
        await store.Run(
            () =>
            {
                if (store.Global.Engines.Find(request.EngineId) is { } engine)
                {
                    bool lacksMore = rules.SignsIn(engine) ? state is { IsSignedIn: false, IsUnknown: false } : engine is { IsUnready: true, NeedsUpdate: false };
                    engine.NeedsUpdate = state.NeedsTool;
                    engine.IsUnready = state.NeedsTool || lacksMore;

                    // The next one to log in may be another account, whose services nobody chose.
                    if (request.Action == ProviderAction.SignOut && !state.IsSignedIn)
                    {
                        foreach (EngineData other in store.Global.Engines.Where(other => other.ComputerId == engine.ComputerId && other.SignInId == engine.SignInId))
                        {
                            other.Connectors = [];
                        }
                    }
                }
            },
            cancellation);
        return state;
    }

    private async Task<Done> ReadUsage(ReadEngineUsage request, Caller caller, CancellationToken cancellation = default)
    {
        (string RunnerId, RunnerQuery Query)? due = await store.Run<(string, RunnerQuery)?>(
            () =>
            {
                EngineData engine = Mine(request.EngineId, caller);
                if (!rules.SignsIn(engine) || engine.IsUnready || !link.IsOnline(engine.ComputerId!)
                    || (readings.TryGetValue(engine.Id, out DateTimeOffset last) && time.GetUtcNow() < last.AddMinutes(1)))
                {
                    return null;
                }

                // Noted before the answer, so that others do not ask meanwhile.
                readings[engine.Id] = time.GetUtcNow();
                RunnerData runner = Own(engine.ComputerId!, caller);
                return (runner.Id, Query(runner, RunnerQueryKind.Usage, engine.Provider) with { EngineId = engine.Id, SignInId = engine.SignInId, Address = engine.Address });
            },
            cancellation);
        if (due is not { } read)
        {
            return new();
        }

        ReportAnswer answer = await asks.Ask(read.RunnerId, read.Query, TimeSpan.FromSeconds(30), cancellation: cancellation);
        if (answer.Problem is not null)
        {
            throw new DevException("The usage could not be read.");
        }

        await store.Run(
            () =>
            {
                if (store.Global.Engines.Find(request.EngineId) is { } engine)
                {
                    limits.Record(engine, 0, answer.Usage, isWhole: true);
                }
            },
            cancellation);
        return new();
    }

    private async Task<IdResult> SaveImages(SaveImageEngine request, Caller caller, CancellationToken cancellation = default)
    {
        (string id, RunnerQuery? key) = await store.Run(() => SavedImages(request, caller), cancellation);
        if (key is null)
        {
            return new() { Id = id };
        }

        ReportAnswer answer = await asks.Ask(request.RunnerId, key, cancellation: cancellation);
        if (answer.Problem is { } problem)
        {
            throw new DevException($"The key was not saved. {problem}");
        }

        await store.Run(
            () =>
            {
                if (store.Global.ImageEngines.Find(id) is { } engine)
                {
                    engine.HasKey = key.ApiKey!.Length > 0;
                    engine.IsUnready = !engine.IsLocal && !engine.HasKey;
                }
            },
            cancellation);
        return new() { Id = id };
    }

    private (string Id, RunnerQuery? Key) SavedImages(SaveImageEngine request, Caller caller)
    {
        RunnerData runner = Own(request.RunnerId, caller);
        ImageEngineInfo info = request.Engine;
        ImageEngineData? saved = info.Id.Length == 0 ? null : MineImages(info.Id, caller);
        if (saved is null)
        {
            RequireDeveloper(caller);
            if (!link.IsOnline(runner.Id))
            {
                throw new DevException($"Turn the runner on {runner.Name} on to add an image engine.");
            }
        }
        else if (saved.ComputerId != runner.Id || saved.IsLocal != info.IsLocal)
        {
            throw new DevException("An image engine stays on its runner and of its kind. Add another.");
        }

        string name = info.Name.Trim();
        string? server = string.IsNullOrWhiteSpace(info.Server) ? null : info.Server.Trim();
        string? fast = string.IsNullOrWhiteSpace(info.FastModel) ? null : info.FastModel.Trim();
        string? strong = string.IsNullOrWhiteSpace(info.StrongModel) ? null : info.StrongModel.Trim();
        if (fast is { Length: > 200 } || strong is { Length: > 200 })
        {
            throw new DevException("That is not a model's name.");
        }

        if (name.Length is 0 or > 40 || info.LimitImages <= 0 || info.SharedImages <= 0 || info.LimitPeriodHours is < 0 or > 24 * 31)
        {
            throw new DevException("An image engine needs a name of up to 40 characters and limits above zero.");
        }

        if (info.LimitImages is { } own && info.SharedImages > own)
        {
            throw new DevException("The shared limit can be no higher than your own.");
        }

        if (info.IsLocal && (server is null || !Uri.TryCreate(server, UriKind.Absolute, out Uri? address) || address.Scheme is not ("http" or "https")))
        {
            throw new DevException("A local image engine needs the address of its server.");
        }

        ImageEngineData engine = saved ?? new() { Id = Ids.New(), OwnerId = caller.Require().Id, ComputerId = runner.Id, IsLocal = info.IsLocal, IsUnready = !info.IsLocal };
        bool changesKey = !info.IsLocal && info.ApiKey is { } given && (given.Trim().Length > 0 || engine.HasKey);
        if (changesKey && !link.IsOnline(runner.Id))
        {
            throw new DevException($"Turn the runner on {runner.Name} on to change the key.");
        }

        engine.Name = name;
        engine.Server = info.IsLocal ? server : null;
        (engine.FastModel, engine.StrongModel) = (fast, strong);
        engine.LimitImages = info.LimitImages;
        engine.SharedImages = info.SharedImages;
        engine.LimitPeriodHours = info.LimitPeriodHours > 0 ? info.LimitPeriodHours : 24;
        if (saved is null)
        {
            store.Global.ImageEngines.Add(engine);
            store.Defer(_ =>
            {
                link.Signal(runner.Id);
                return Task.CompletedTask;
            });
        }

        return (engine.Id, changesKey ? Query(runner, RunnerQueryKind.Key, ProviderKind.Codex) with { EngineId = engine.Id, ApiKey = info.ApiKey!.Trim() } : null);
    }

    private async Task<ModelList> ImageModels(ListImageModels request, Caller caller, CancellationToken cancellation = default)
    {
        (string runnerId, RunnerQuery query) = await store.Run(
            () =>
            {
                ImageEngineData? engine = request.ImageEngineId is { } id ? MineImages(id, caller) : null;
                if (engine is null)
                {
                    RequireDeveloper(caller);
                }

                RunnerData runner = Own(engine?.ComputerId ?? request.RunnerId ?? string.Empty, caller);
                bool isLocal = engine?.IsLocal ?? request.IsLocal;
                string? server = string.IsNullOrWhiteSpace(request.Server) ? engine?.Server : request.Server.Trim();
                return (runner.Id, Query(runner, RunnerQueryKind.ImageModels, ProviderKind.Codex) with
                {
                    EngineId = engine?.Id,
                    ApiKey = isLocal || string.IsNullOrWhiteSpace(request.ApiKey) ? null : request.ApiKey.Trim(),
                    ImageService = new() { IsLocal = isLocal, Server = isLocal ? server : null },
                });
            },
            cancellation);
        ReportAnswer answer = await asks.Ask(runnerId, query, cancellation: cancellation);
        if (query is { ApiKey: null, EngineId: { } asked } && answer.Models is { Models.Count: > 0 } offered)
        {
            await store.Run(
                () =>
                {
                    if (store.Global.ImageEngines.Find(asked) is { } engine)
                    {
                        HashSet<string> names = [.. offered.Models.Select(model => model.Name)];
                        engines.GiveUp(engine, [.. new[] { engine.FastModel, engine.StrongModel }.OfType<string>().Where(model => !names.Contains(model))]);
                    }
                },
                cancellation);
        }

        return answer.Models ?? new() { Problem = answer.Problem };
    }
}
