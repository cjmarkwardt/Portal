namespace Markwardt.Portal.Dev;

/// <summary>Who a piece of work is for and whose files it gets.</summary>
internal sealed record AgentUse
{
    /// <summary>Who started or prompted it, or null for work of the suite.</summary>
    public string? UserId { get; init; }

    /// <summary>The product worked on, or null for none in particular.</summary>
    public ProductData? Product { get; init; }

    /// <summary>The line worked on, for what it uses.</summary>
    public LineData? Line { get; init; }

    // A short question, which takes no session and waits for none.
    public bool IsAside { get; init; }

    // A script of a release, which uses no AI: usage and session limits do not hold it, nor a sign-in.
    public bool IsScript { get; init; }
}

/// <summary>One engine and its settings that an agent comes down to.</summary>
internal sealed record AgentLeaf
{
    /// <summary>The engine.</summary>
    public required EngineData Engine { get; init; }

    /// <summary>The model, or null for the provider's own choice.</summary>
    public string? Model { get; init; }

    /// <summary>The effort, or null for the model's own.</summary>
    public string? Effort { get; init; }

    /// <summary>The personal agent it was reached through.</summary>
    public required AgentData Entry { get; init; }

    /// <summary>Whether a suite agent led to that personal agent.</summary>
    public bool IsViaSuite { get; init; }

    /// <summary>How work on it makes images.</summary>
    public ImageUse? Image { get; init; }

    // The agents it was reached through, each of which counts the work and may hold only so much at once.
    public IReadOnlyList<(string Id, int? Max)> Through { get; init; } = [];

    /// <summary>Whether one of those is paused.</summary>
    public bool IsPaused { get; init; }
}

/// <summary>What a piece of work was given.</summary>
internal sealed record Assignment
{
    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }

    /// <summary>The agent as shown.</summary>
    public required string Name { get; init; }

    /// <summary>The engine and settings.</summary>
    public required AgentLeaf Leaf { get; init; }

    /// <summary>Whether it is work of the engine's owner.</summary>
    public bool IsOwn { get; init; }
}

/// <summary>A helper that a job can be handed out with.</summary>
internal sealed record HelperChoice
{
    /// <summary>The agent that helps.</summary>
    public required AgentData Agent { get; init; }

    /// <summary>What to use it for.</summary>
    public required string Purpose { get; init; }

    /// <summary>The engine and settings it runs on.</summary>
    public required AgentLeaf Leaf { get; init; }
}

/// <summary>Agents in suites: what they come down to, who may use them and what is available.</summary>
internal interface IAgents
{
    /// <summary>A suite agent, or a personal agent added to the suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">The agent.</param>
    /// <returns>The agent, or null.</returns>
    AgentData? Find(SuiteState suite, string? agentId);

    /// <summary>Whether everyone who may run AI work may pick an agent: a suite agent, or a shared one.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">The agent.</param>
    /// <returns>Whether so.</returns>
    bool IsOpen(SuiteState suite, string agentId);

    /// <summary>Whether someone may put work on an agent.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who.</param>
    /// <param name="agentId">The agent.</param>
    /// <returns>Whether they may.</returns>
    bool MayPut(SuiteState suite, string userId, string agentId);

    /// <summary>Whether someone may prompt a change on an agent: it is open to them, or its owner lets others use this change.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="agentId">Its agent.</param>
    /// <param name="userId">Who.</param>
    /// <returns>Whether they may.</returns>
    bool MayPrompt(SuiteState suite, ChangeData change, string agentId, string userId);

    /// <summary>The agent new changes of a product take, which every use that sets none falls back to.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product, or null for the suite itself.</param>
    /// <returns>It, or null.</returns>
    string? Default(SuiteState suite, ProductData? product);

    /// <summary>The agents set for a use: the product's own, or else the suite's.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="kind">The use.</param>
    /// <param name="product">The product it is about, or null for the whole suite.</param>
    /// <returns>The groups that take turns and fall back, none when it is left empty.</returns>
    IReadOnlyList<IReadOnlyList<string>> Set(SuiteState suite, DefaultUse kind, ProductData? product);

    /// <summary>The agents of a use: what is set for it, or the agent of new changes.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="kind">The use.</param>
    /// <param name="product">The product it is about, or null for the whole suite.</param>
    /// <returns>The groups that take turns and fall back, none when nothing is set.</returns>
    IReadOnlyList<IReadOnlyList<string>> For(SuiteState suite, DefaultUse kind, ProductData? product);

    /// <summary>The agent of a change: its own, or the default.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>It, or null.</returns>
    string? Of(SuiteState suite, ChangeData change);

    /// <summary>An agent as shown.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">Which.</param>
    /// <returns>The name.</returns>
    string Name(SuiteState suite, string? agentId);

    /// <summary>The engines an agent comes down to, in the groups that take turns and fall back.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">Which.</param>
    /// <returns>The groups.</returns>
    IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(SuiteState suite, string agentId);

    /// <summary>The engines a personal agent comes down to, outside any suite.</summary>
    /// <param name="agent">The agent.</param>
    /// <returns>The groups.</returns>
    IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(AgentData agent);

    /// <summary>Whether anything of an agent can take work now.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">Which.</param>
    /// <param name="use">For whom and on what.</param>
    /// <returns>Whether so.</returns>
    bool IsAvailable(SuiteState suite, string agentId, AgentUse use);

    // Available, and with a session free for work to start now.
    bool HasRoom(SuiteState suite, string agentId, AgentUse use);

    /// <summary>Whether an agent can take no work because it, or all it could do the work with, is paused.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">Which.</param>
    /// <param name="use">For whom and on what.</param>
    /// <returns>Whether so.</returns>
    bool IsPaused(SuiteState suite, string agentId, AgentUse use);

    /// <summary>Gives a piece of work an engine of an agent: the one it had while that is available, else the next in turn.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">The agent.</param>
    /// <param name="use">For whom and on what.</param>
    /// <param name="keep">What it was given before.</param>
    /// <returns>What it gets, or null when nothing is available.</returns>
    Assignment? Choose(SuiteState suite, string agentId, AgentUse use, AgentTarget? keep = null);

    /// <summary>Gives a piece of work one of the agents of a use, in turn and with fallback.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="kind">The use.</param>
    /// <param name="use">For whom and on what.</param>
    /// <returns>What it gets, or null when nothing is available.</returns>
    Assignment? Choose(SuiteState suite, DefaultUse kind, AgentUse use);

    /// <summary>Gives a piece of work one of several agents, in turn and with fallback.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="groups">The groups.</param>
    /// <param name="use">For whom and on what.</param>
    /// <param name="turns">Names whose turns these are.</param>
    /// <returns>What it gets, or null when nothing is available.</returns>
    Assignment? Choose(SuiteState suite, IReadOnlyList<IReadOnlyList<string>> groups, AgentUse use, string turns);

    /// <summary>Why nothing of an agent can take work, naming no engine.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">The agent.</param>
    /// <param name="use">For whom and on what.</param>
    /// <returns>The reason.</returns>
    string Why(SuiteState suite, string? agentId, AgentUse use);

    /// <summary>An agent's models and usage as someone sees them, naming no engine.</summary>
    /// <param name="groups">What it comes down to.</param>
    /// <param name="viewerId">Who looks.</param>
    /// <param name="isAvailable">Whether an engine of it can take their work now.</param>
    /// <param name="inUse">The engine in use.</param>
    /// <returns>The usage.</returns>
    AgentUsage Usage(IReadOnlyList<IReadOnlyList<AgentLeaf>> groups, string? viewerId, Func<AgentLeaf, bool>? isAvailable = null, string? inUse = null);

    /// <summary>The models and usage of an agent of a suite as someone sees them.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">Which.</param>
    /// <param name="use">Who looks and at what.</param>
    /// <param name="inUse">The engine in use.</param>
    /// <returns>The usage.</returns>
    AgentUsage Usage(SuiteState suite, string agentId, AgentUse use, string? inUse = null);

    /// <summary>The agents that help in work put on a personal agent: its own helpers, or else those of the agents it borrows.</summary>
    /// <param name="agent">The agent.</param>
    /// <param name="saving">An agent as it is about to be saved, to go by in place of what is kept of it, or null.</param>
    /// <returns>The helpers that are there.</returns>
    IReadOnlyList<AgentData> HelpersOf(AgentData agent, AgentData? saving = null);

    /// <summary>
    /// The helpers of a job as it is handed to its runner: each on its first engine there that can take the work now, and
    /// none that has no such engine or that its agent, being shared, may not name.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="product">The product it works on.</param>
    /// <param name="line">The line it works on.</param>
    /// <returns>The helpers, and whether the AI may start some on its own model too.</returns>
    (IReadOnlyList<HelperChoice> Helpers, bool HelpsItself) Helpers(SuiteState suite, JobData job, ProductData product, LineData line);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="access">The roles.</param>
/// <param name="engines">The engines.</param>
/// <param name="limits">Their limits.</param>
/// <param name="lines">What lines use.</param>
internal sealed class Agents(IStore store, IAccess access, IEngines engines, IEngineLimits limits, ILineRules lines) : IAgents
{
    /// <inheritdoc />
    public AgentData? Find(SuiteState suite, string? agentId)
        => agentId is null ? null
            : suite.Data.Agents.FirstOrDefault(agent => agent.Id == agentId)
                ?? (suite.Data.Added.ContainsKey(agentId) ? store.Global.Agents.Find(agentId) : null);

    /// <inheritdoc />
    public bool IsOpen(SuiteState suite, string agentId)
        => suite.Data.Agents.Any(agent => agent.Id == agentId) || (suite.Data.Added.GetValueOrDefault(agentId)?.IsShared == true && Find(suite, agentId) is not null);

    /// <inheritdoc />
    public bool MayPut(SuiteState suite, string userId, string agentId)
        => IsOpen(suite, agentId) || Find(suite, agentId)?.OwnerId == userId;

    /// <inheritdoc />
    public bool MayPrompt(SuiteState suite, ChangeData change, string agentId, string userId)
        => Find(suite, agentId) is null
            || MayPut(suite, userId, agentId)
            || (change.AgentId == agentId && (change.OthersCanUse ?? suite.Data.Added.GetValueOrDefault(agentId)?.OthersCanUse == true));

    /// <inheritdoc />
    public string? Default(SuiteState suite, ProductData? product)
        => Set(suite, DefaultUse.NewChanges, product).SelectMany(group => group).FirstOrDefault();

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<string>> Set(SuiteState suite, DefaultUse kind, ProductData? product)
        => SetBy(suite, kind, product).Groups;

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<string>> For(SuiteState suite, DefaultUse kind, ProductData? product)
        => Set(suite, kind, product) is { Count: > 0 } own ? own : Default(suite, product) is { } usual ? [[usual]] : [];

    /// <inheritdoc />
    public string? Of(SuiteState suite, ChangeData change)
        => change.AgentId ?? Default(suite, suite.Products.Find(change.ProductId));

    /// <inheritdoc />
    public string Name(SuiteState suite, string? agentId)
        => agentId is null ? "No agent" : Find(suite, agentId)?.Name ?? "A removed agent";

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(SuiteState suite, string agentId)
        => Find(suite, agentId) is not { } agent ? []
            : agent.OwnerId.Length == 0 ? OfSuite(suite, agent, [])
            : OfPerson(agent, agent, false, null, []);

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(AgentData agent)
        => OfPerson(agent, agent, false, null, []);

    /// <inheritdoc />
    public bool IsAvailable(SuiteState suite, string agentId, AgentUse use)
        => Leaves(suite, agentId).Any(group => group.Any(leaf => IsAvailable(suite, leaf, use)));

    /// <inheritdoc />
    public bool HasRoom(SuiteState suite, string agentId, AgentUse use)
        => Leaves(suite, agentId).Any(group => group.Any(leaf => IsFree(suite, leaf, use)));

    /// <inheritdoc />
    public bool IsPaused(SuiteState suite, string agentId, AgentUse use)
        => Leaves(suite, agentId).SelectMany(group => group).Where(leaf => May(suite, leaf, use)).ToList() is { Count: > 0 } allowed && allowed.All(leaf => leaf.IsPaused);

    /// <inheritdoc />
    public Assignment? Choose(SuiteState suite, string agentId, AgentUse use, AgentTarget? keep = null)
    {
        IReadOnlyList<IReadOnlyList<AgentLeaf>> groups = Leaves(suite, agentId);
        AgentLeaf? chosen = keep is null ? null : groups.SelectMany(group => group)
            .FirstOrDefault(leaf => leaf.Engine.Id == keep.EngineId && leaf.Model == keep.Model && leaf.Effort == keep.Effort && IsFree(suite, leaf, use));
        for (int index = 0; chosen is null && index < groups.Count; index++)
        {
            chosen = Next(suite, groups[index], $"{agentId}/{index}", leaf => IsFree(suite, leaf, use));
        }

        return chosen is null ? null : new() { AgentId = agentId, Name = Name(suite, agentId), Leaf = chosen, IsOwn = IsOwn(chosen, use.UserId) };
    }

    /// <inheritdoc />
    public Assignment? Choose(SuiteState suite, DefaultUse kind, AgentUse use)
    {
        // A product's own agents take turns of their own.
        bool isOwn = SetBy(suite, kind, use.Product).IsOwn;
        return Choose(suite, For(suite, kind, use.Product), use, isOwn ? $"{kind}/{use.Product!.Id}" : $"{kind}");
    }

    /// <inheritdoc />
    public Assignment? Choose(SuiteState suite, IReadOnlyList<IReadOnlyList<string>> groups, AgentUse use, string turns)
    {
        for (int index = 0; index < groups.Count; index++)
        {
            if (Next(suite, groups[index], $"{turns}/{index}", agentId => HasRoom(suite, agentId, use)) is { } chosen)
            {
                return Choose(suite, chosen, use);
            }
        }

        return null;
    }

    /// <inheritdoc />
    public string Why(SuiteState suite, string? agentId, AgentUse use)
    {
        if (agentId is null)
        {
            return "No agent is set.";
        }

        if (Find(suite, agentId) is null)
        {
            return "Its agent is gone. Choose another.";
        }

        List<AgentLeaf> leaves = [.. Leaves(suite, agentId).SelectMany(group => group)];
        if (leaves.Count == 0)
        {
            return "Waiting: its agent has nothing set up.";
        }

        List<AgentLeaf> allowed = [.. leaves.Where(leaf => May(suite, leaf, use))];
        if (allowed.Count == 0)
        {
            return "Waiting: its agent may not be used here.";
        }

        allowed.RemoveAll(leaf => leaf.IsPaused);
        return allowed.Count == 0 ? "Waiting: its agent is paused."
            : use.IsScript ? "Waiting for a runner of the Releases agent."
            : allowed.Any(leaf => engines.IsReady(leaf.Engine) && limits.IsOver(leaf.Engine, IsOwn(leaf, use.UserId), leaf.Model)) ? "Waiting: at the usage limit."
            : allowed.All(leaf => leaf.Engine.IsUnready) ? "Waiting: its agent needs logging in, a key or an update."
            : allowed.Any(leaf => engines.IsReady(leaf.Engine) && IsAtSessions(leaf)) ? "Waiting: at the session limit."
            : allowed.Any(leaf => engines.IsReady(leaf.Engine) && IsBusy(leaf.Engine)) ? "Waiting for the local model."
            : "Waiting for a runner.";
    }

    /// <inheritdoc />
    public AgentUsage Usage(IReadOnlyList<IReadOnlyList<AgentLeaf>> groups, string? viewerId, Func<AgentLeaf, bool>? isAvailable = null, string? inUse = null)
    {
        bool Available(AgentLeaf leaf)
            => isAvailable?.Invoke(leaf) ?? (!leaf.IsPaused && engines.IsReady(leaf.Engine) && !limits.IsOver(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model));

        List<AgentLeaf> leaves = [.. groups.SelectMany(group => group)];
        bool any = leaves.Any(Available);
        List<AgentLeaf> over = any ? [] : [.. leaves.Where(leaf => !leaf.IsPaused && engines.IsReady(leaf.Engine) && limits.IsOver(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model))];
        ImageUse? image = leaves.Select(leaf => leaf.Image).FirstOrDefault(use => use is not null);
        ImageEngineData? images = engines.FindImages(image?.ImageEngineId);
        return new()
        {
            Groups = [.. groups.Select(group => new UsageGroup
            {
                Models = [.. group.Select(leaf => new AgentModel { Provider = leaf.Engine.Provider, Model = leaf.Model, Effort = leaf.Effort }).Distinct()],
                Engines = [.. group.GroupBy(leaf => leaf.Engine.Id).Select(targets =>
                {
                    AgentLeaf leaf = targets.First();
                    IReadOnlyList<UsageWindow> windows = limits.View(leaf.Engine, IsOwn(leaf, viewerId));
                    return new UsageEngine
                    {
                        // A secondary limit is shown with an agent only when one of its models is the agent's.
                        Windows = [.. windows.Where(window => targets.Any(target => limits.Covers(target.Engine, window, target.Model)))],
                        IsUnlimited = windows.Count == 0 && (leaf.Engine.HasKey || leaf.Engine.Provider == ProviderKind.Local),
                        IsInUse = leaf.Engine.Id == inUse,
                        IsAvailable = targets.Any(Available),
                    };
                })],
            })],
            IsAvailable = any,
            IsPaused = leaves.Count > 0 && leaves.All(leaf => leaf.IsPaused),
            IsAtLimit = over.Count > 0,
            LimitedBy = LimitedBy(over, viewerId),
            Resets = over.Select(leaf => limits.RoomAt(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model)).Min(),
            Images = images is null ? null : limits.View(images, images.OwnerId == viewerId),
        };
    }

    /// <inheritdoc />
    public AgentUsage Usage(SuiteState suite, string agentId, AgentUse use, string? inUse = null)
        => Usage(Leaves(suite, agentId), use.UserId, leaf => IsAvailable(suite, leaf, use), inUse);

    /// <inheritdoc />
    public IReadOnlyList<AgentData> HelpersOf(AgentData agent, AgentData? saving = null)
    {
        HashSet<string> seen = [];
        IEnumerable<AgentData> Of(AgentData at)
            => !seen.Add(at.Id) ? []
                : SetsHelpers(at) ? at.Helpers.Select(helper => Next(at, helper.AgentId)).OfType<AgentData>()
                : at.Groups.SelectMany(group => group).Select(target => Next(at, target.AgentId)).OfType<AgentData>().SelectMany(Of);

        AgentData? Next(AgentData from, string? id)
            => id is not null && id == saving?.Id ? saving : store.Global.Agents.Find(id) is { } found && found.OwnerId == from.OwnerId ? found : null;

        return [.. Of(agent.Id == saving?.Id ? saving : agent).DistinctBy(helper => helper.Id)];
    }

    /// <inheritdoc />
    public (IReadOnlyList<HelperChoice> Helpers, bool HelpsItself) Helpers(SuiteState suite, JobData job, ProductData product, LineData line)
    {
        // As with images, the first agent on the way to the engine that sets its own decides.
        List<AgentData> through = [.. job.AgentIds.Select(store.Global.Agents.Find).OfType<AgentData>()];
        if (through.FirstOrDefault(SetsHelpers) is not { } source)
        {
            return ([], false);
        }

        bool isViaSuite = suite.Data.Agents.Any(agent => agent.Id == job.AgentIds[0]);
        bool isShared = isViaSuite || suite.Data.Added.GetValueOrDefault(through[0].Id)?.IsShared == true;
        AgentUse use = new() { UserId = job.IsOwn ? job.OwnerId : null, Product = product, Line = line };
        List<HelperChoice> helpers = [];
        foreach (AgentHelper helper in source.Helpers)
        {
            if (store.Global.Agents.Find(helper.AgentId) is { } agent && agent.OwnerId == source.OwnerId
                && (!isShared || suite.Data.Added.GetValueOrDefault(agent.Id)?.IsShared == true)
                && Leaves(agent).SelectMany(group => group).Select(leaf => leaf with { IsViaSuite = isViaSuite })
                    .FirstOrDefault(leaf => leaf.Engine.ComputerId == job.ComputerId && IsAvailable(suite, leaf, use)) is { } found)
            {
                helpers.Add(new() { Agent = agent, Purpose = helper.Purpose, Leaf = found });
            }
        }

        return (helpers, source.HelpsItself);
    }

    private bool SetsHelpers(AgentData agent)
        => agent.Helpers.Count > 0 || agent.HelpsItself;

    // Named only when nothing but secondary limits hold the agent.
    private string? LimitedBy(IReadOnlyList<AgentLeaf> over, string? viewerId)
    {
        List<string?> holding = [.. over.Select(leaf => limits.Holding(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model))];
        return holding.Count > 0 && holding.All(scope => scope is not null) ? string.Join(", ", holding.Distinct()) : null;
    }

    // What is set for a use and is still there, by the product or else the suite.
    private (IReadOnlyList<IReadOnlyList<string>> Groups, bool IsOwn) SetBy(SuiteState suite, DefaultUse kind, ProductData? product)
    {
        IReadOnlyList<IReadOnlyList<string>> There(Dictionary<DefaultUse, List<List<string>>>? defaults)
            => [.. (defaults?.GetValueOrDefault(kind) ?? []).Select(group => (IReadOnlyList<string>)[.. group.Where(agentId => Find(suite, agentId) is not null)]).Where(group => group.Count > 0)];

        return !suite.Data.IsSingle && There(product?.Defaults) is { Count: > 0 } own ? (own, true) : (There(suite.Data.Defaults), false);
    }

    private bool IsOwn(AgentLeaf leaf, string? userId)
        => leaf.Engine.OwnerId == userId;

    private bool IsAvailable(SuiteState suite, AgentLeaf leaf, AgentUse use)
        => !leaf.IsPaused && May(suite, leaf, use) && (use.IsScript
            ? engines.IsReachable(leaf.Engine)
            : engines.IsReady(leaf.Engine) && !limits.IsOver(leaf.Engine, IsOwn(leaf, use.UserId), leaf.Model));

    private bool IsFree(SuiteState suite, AgentLeaf leaf, AgentUse use)
        => IsAvailable(suite, leaf, use) && (use.IsAside || use.IsScript || !IsFull(leaf));

    private bool IsFull(AgentLeaf leaf)
        => IsBusy(leaf.Engine) || IsAtSessions(leaf);

    // A model server that takes one prompt at a time is full while anything runs on it, a short question included,
    // whichever engine and registration of its computer that is through.
    private bool IsBusy(EngineData engine)
    {
        if (Served(engine) is not { } server)
        {
            return false;
        }

        HashSet<string> held = [.. store.Global.Engines.Where(other => Served(other) == server).Select(other => other.Id)];
        return store.Suites.SelectMany(suite => suite.Jobs.Peek()).Any(job => job.Kind != JobKind.Script && job.EngineId is { } engineId && held.Contains(engineId));
    }

    private (string Computer, string Server)? Served(EngineData engine)
        => engine is { Provider: ProviderKind.Local, IsOnePromptAtATime: true, ComputerId: { } computerId }
            ? (store.Global.Runners.Find(computerId) is { MachineId: { Length: > 0 } machine } ? machine : computerId, Uri.TryCreate(engine.Server ?? "http://localhost:11434", UriKind.Absolute, out Uri? address) ? address.Authority : engine.Server!)
            : null;

    // Work that alters files is a session, in whichever suite it runs.
    private bool IsAtSessions(AgentLeaf leaf)
    {
        if (leaf.Engine.MaxSessions is null && leaf.Through.All(agent => agent.Max is null))
        {
            return false;
        }

        List<JobData> running = [.. store.Suites.SelectMany(suite => suite.Jobs.Peek()).Where(job => job.Kind is JobKind.Work or JobKind.Merge or JobKind.Update or JobKind.Fix)];
        return (leaf.Engine.MaxSessions is { } most && running.Count(job => job.EngineId == leaf.Engine.Id) >= most)
            || leaf.Through.Any(agent => agent.Max is { } max && running.Count(job => job.AgentIds.Contains(agent.Id)) >= max);
    }

    private bool May(SuiteState suite, AgentLeaf leaf, AgentUse use)
        => access.Actual(() =>
        {
            // Another's agent is used only where its owner is a Host, and through a suite agent only a Host of the suite.
            string owner = leaf.Entry.OwnerId;
            if ((leaf.IsViaSuite || owner != use.UserId) && access.RoleOf(suite.Data, owner, leaf.IsViaSuite ? null : use.Product) < Role.Host)
            {
                return false;
            }

            // Work puts the files on the computer of the engine's owner.
            return use.Product is null || new[] { use.Product.Id }
                .Concat(use.Line is null ? [] : lines.Closure(suite, use.Line).Select(used => used.ProductId))
                .All(productId => access.Has(suite.Data, leaf.Engine.OwnerId, PermissionKeys.SeeFiles, suite.Products.Find(productId)));
        });

    private T? Next<T>(SuiteState suite, IReadOnlyList<T> group, string turns, Func<T, bool> isAvailable)
        where T : class
    {
        int turn = suite.Data.Turns.GetValueOrDefault(turns);
        for (int step = 0; step < group.Count; step++)
        {
            int index = (turn + step) % group.Count;
            if (isAvailable(group[index]))
            {
                if (group.Count > 1)
                {
                    suite.Data.Turns[turns] = (index + 1) % group.Count;
                }

                return group[index];
            }
        }

        return null;
    }

    private IReadOnlyList<IReadOnlyList<AgentLeaf>> OfSuite(SuiteState suite, AgentData agent, HashSet<string> path)
        => Flatten(agent, path, target =>
            target.AgentId is not { } agentId || Find(suite, agentId) is not { } other ? []
                : other.OwnerId.Length == 0 ? OfSuite(suite, other, path)
                : suite.Data.Added[agentId].IsShared ? OfPerson(other, other, true, null, path)
                : []);

    private IReadOnlyList<IReadOnlyList<AgentLeaf>> OfPerson(AgentData agent, AgentData entry, bool isViaSuite, ImageUse? image, HashSet<string> path)
    {
        // What an agent borrows takes its images from it, unless the agent names its own.
        image ??= engines.FindImages(agent.ImageEngineId) is { } images && images.OwnerId == agent.OwnerId
            ? new() { ImageEngineId = images.Id, Quality = agent.ImageQuality, Edits = agent.EditsImages }
            : null;
        return Flatten(agent, path, target =>
        {
            if (target.EngineId is { } engineId)
            {
                return engines.Find(engineId) is { } engine && engine.OwnerId == agent.OwnerId
                    ? [[new AgentLeaf { Engine = engine, Model = target.Model, Effort = target.Effort, Entry = entry, IsViaSuite = isViaSuite, Image = image }]]
                    : [];
            }

            return store.Global.Agents.Find(target.AgentId) is { } other && other.OwnerId == agent.OwnerId
                ? OfPerson(other, entry, isViaSuite, image, path)
                : [];
        });
    }

    // An agent named in a group brings its first group into it, and its further groups follow that one. One that comes to
    // point back to itself brings nothing there.
    private IReadOnlyList<IReadOnlyList<AgentLeaf>> Flatten(AgentData agent, HashSet<string> path, Func<AgentTarget, IReadOnlyList<IReadOnlyList<AgentLeaf>>> resolve)
    {
        if (!path.Add(agent.Id))
        {
            return [];
        }

        List<IReadOnlyList<AgentLeaf>> groups = [];
        foreach (IReadOnlyList<AgentTarget> group in agent.Groups)
        {
            List<AgentLeaf> first = [];
            List<IReadOnlyList<AgentLeaf>> later = [];
            foreach (IReadOnlyList<IReadOnlyList<AgentLeaf>> found in group.Select(resolve))
            {
                if (found.Count > 0)
                {
                    first.AddRange(found[0]);
                    later.AddRange(found.Skip(1));
                }
            }

            if (first.Count > 0)
            {
                groups.Add(first);
            }

            groups.AddRange(later);
        }

        path.Remove(agent.Id);
        return [.. groups.Select(group => (IReadOnlyList<AgentLeaf>)[.. group.Select(leaf => leaf with { Through = [(agent.Id, agent.MaxSessions), .. leaf.Through], IsPaused = leaf.IsPaused || agent.IsPaused })])];
    }
}
