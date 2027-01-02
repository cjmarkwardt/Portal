namespace Markwardt.Portal.Dev;

/// <summary>Requests about the viewer's runners and what is on them.</summary>
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="pairing">The registration codes.</param>
/// <param name="runners">The runners.</param>
/// <param name="downloads">The runner packages.</param>
/// <param name="link">Which runners are connected.</param>
/// <param name="rules">What engines are held to.</param>
/// <param name="limits">The engine limits.</param>
internal sealed class RunnerHandlers(IStore store, IAccess access, IPairing pairing, IRunnerService runners, IRunnerDownloads downloads, IRunnerLink link, IEngineRules rules, IEngineLimits limits) : IHandlers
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
        rpc.Do<RenameRunner>(Rename);
    }

    private void Rename(RenameRunner request, Caller caller)
    {
        RunnerData runner = Own(request.RunnerId, caller);
        string name = request.Name.Trim();
        if (name.Length is 0 or > 80)
        {
            throw new DevException("Give the runner a name of at most 80 characters.");
        }

        runner.Name = name;
        string key = RunnerNameData.Key(runner.UserId, runner.MachineId);
        (store.Global.RunnerNames.Find(key) ?? store.Global.RunnerNames.Add(new() { Id = key })).Name = name;
    }

    private bool CanRegister(string userId)
        => store.Suites.Any(suite => access.HasAnywhere(suite, userId, PermissionKeys.Develop));

    private RunnerData Own(string runnerId, Caller caller)
        => store.Global.Runners.Find(runnerId) is { IsRemoved: false } own && own.UserId == caller.Require().Id ? own : throw new DevException("Choose one of your runners.");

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
        List<EngineData> engines = [.. store.Global.Engines.Where(engine => engine.ComputerId == runner.Id).OrderBy(engine => engine.Name)];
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
            Engines = [.. engines.Select(engine => new RunnerEngine
            {
                Engine = Info(engine, engines, runner, isOnline),
                Agents = Using(engine.OwnerId!, agent => agent.Groups.Any(group => group.Any(target => target.EngineId == engine.Id))),
            })],
            ImageEngines = [.. store.Global.ImageEngines.Where(engine => engine.ComputerId == runner.Id).OrderBy(engine => engine.Name).Select(engine => new RunnerImageEngine
            {
                Engine = new()
                {
                    Id = engine.Id,
                    Name = engine.Name,
                    IsLocal = engine.IsLocal,
                    Server = engine.Server,
                    FastModel = engine.FastModel,
                    StrongModel = engine.StrongModel,
                    HasKey = engine.HasKey,
                    LimitImages = engine.LimitImages,
                    SharedImages = engine.SharedImages,
                    LimitPeriodHours = engine.LimitPeriodHours,
                    Used = limits.Made(engine),
                    RunnerName = runner.Name,
                    IsOnline = isOnline,
                },
                Agents = Using(engine.OwnerId, agent => agent.ImageEngineId == engine.Id),
            })],
        };
    }

    private IReadOnlyList<string> Using(string ownerId, Func<AgentData, bool> uses)
        => [.. store.Global.Agents.Where(agent => agent.OwnerId == ownerId && uses(agent)).Select(agent => agent.Name).Order()];

    private EngineInfo Info(EngineData engine, IReadOnlyList<EngineData> siblings, RunnerData runner, bool isOnline)
        => new()
        {
            Id = engine.Id,
            Name = engine.Name,
            Provider = engine.Provider,
            RunnerName = runner.Name,
            IsOnline = isOnline,
            UsesApiKey = engine.HasKey,
            NeedsSignIn = engine is { IsUnready: true, NeedsUpdate: false } && rules.SignsIn(engine),
            NeedsUpdate = engine.NeedsUpdate,
            SignInOf = engine.SignInId is null ? null : siblings.FirstOrDefault(other => other.Id != engine.Id && other.SignInId == engine.SignInId)?.Id,
            Address = engine.Address,
            Connectors = engine.Connectors,
            Server = engine.Server,
            ContextTokens = engine.ContextTokens,
            StartsServer = engine.StartsServer,
            LimitPercent = engine.LimitPercent,
            SharedPercent = engine.SharedPercent,
            IsOnePromptAtATime = engine.IsOnePromptAtATime,
            MaxSessions = engine.MaxSessions,
            LimitTokens = engine.LimitTokens,
            SharedTokens = engine.SharedTokens,
            LimitPeriodHours = engine.LimitPeriodHours,
            Usage = limits.Windows(engine),
            ReadsUsage = isOnline && !engine.IsUnready && rules.SignsIn(engine),
        };
}
