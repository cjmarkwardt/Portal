namespace Markwardt.Portal.Dev;

/// <summary>Who a piece of work is for and whose files it gets.</summary>
internal sealed record AgentUse
{
    /// <summary>Who started or prompted it, or null for a suite job.</summary>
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

/// <summary>One engine and its settings that a level comes down to.</summary>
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

    // The levels it was reached through, each of which counts the work and may hold only so much at once.
    public IReadOnlyList<(string Id, int? Max)> Levels { get; init; } = [];
}

/// <summary>What a piece of work was given.</summary>
internal sealed record Assignment
{
    /// <summary>The agent and level.</summary>
    public required AgentPick Pick { get; init; }

    /// <summary>The agent and level as shown.</summary>
    public required string Name { get; init; }

    /// <summary>The engine and settings.</summary>
    public required AgentLeaf Leaf { get; init; }

    /// <summary>Whether it is work of the engine's owner.</summary>
    public bool IsOwn { get; init; }
}

/// <summary>Agents in suites: what their levels come down to, who may use them and what is available.</summary>
internal interface IAgents
{
    /// <summary>A suite agent, or a personal agent added to the suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="agentId">The agent.</param>
    /// <returns>The agent, or null.</returns>
    AgentData? Find(SuiteState suite, string? agentId);

    /// <summary>An agent and level of a suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="pick">Which.</param>
    /// <returns>Them, or null when either is gone.</returns>
    (AgentData Agent, AgentLevel Level)? Level(SuiteState suite, AgentPick? pick);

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
    /// <param name="pick">Its agent and level.</param>
    /// <param name="userId">Who.</param>
    /// <returns>Whether they may.</returns>
    bool MayPrompt(SuiteState suite, ChangeData change, AgentPick pick, string userId);

    /// <summary>The default agent and level of a product, or of the suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product, or null for the suite itself.</param>
    /// <returns>It, or null.</returns>
    AgentPick? Default(SuiteState suite, ProductData? product);

    /// <summary>The agent and level of a change: its own, or the default.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>It, or null.</returns>
    AgentPick? Of(SuiteState suite, ChangeData change);

    /// <summary>Who does a suite job: what it names, or the default.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="kind">The job.</param>
    /// <param name="product">The product it is for, or null for one of the whole suite.</param>
    /// <returns>The groups that take turns and fall back, none when nothing is set.</returns>
    IReadOnlyList<IReadOnlyList<AgentPick>> Job(SuiteState suite, SuiteJobKind kind, ProductData? product);

    /// <summary>An agent and level as shown, such as "Daily · Standard".</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="pick">Which.</param>
    /// <returns>The name.</returns>
    string Name(SuiteState suite, AgentPick? pick);

    /// <summary>The engines a level comes down to, in the groups that take turns and fall back.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="pick">Which.</param>
    /// <returns>The groups.</returns>
    IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(SuiteState suite, AgentPick pick);

    /// <summary>The engines a level of a personal agent comes down to, outside any suite.</summary>
    /// <param name="agent">The agent.</param>
    /// <param name="level">The level.</param>
    /// <returns>The groups.</returns>
    IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(AgentData agent, AgentLevel level);

    /// <summary>Whether anything in a level can take work now.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="pick">Which.</param>
    /// <param name="use">For whom and on what.</param>
    /// <returns>Whether so.</returns>
    bool IsAvailable(SuiteState suite, AgentPick pick, AgentUse use);

    // Available, and with a session free for work to start now.
    bool HasRoom(SuiteState suite, AgentPick pick, AgentUse use);

    /// <summary>Gives a piece of work an engine of a level: the one it had while that is available, else the next in turn.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="pick">The agent and level.</param>
    /// <param name="use">For whom and on what.</param>
    /// <param name="keep">What it was given before.</param>
    /// <returns>What it gets, or null when nothing is available.</returns>
    Assignment? Choose(SuiteState suite, AgentPick pick, AgentUse use, AgentTarget? keep = null);

    /// <summary>Gives a suite job or cycle one of several agents and levels, in turn and with fallback.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="groups">The groups.</param>
    /// <param name="use">For whom and on what.</param>
    /// <param name="turns">Names whose turns these are.</param>
    /// <returns>What it gets, or null when nothing is available.</returns>
    Assignment? Choose(SuiteState suite, IReadOnlyList<IReadOnlyList<AgentPick>> groups, AgentUse use, string turns);

    /// <summary>Why nothing of a level can take work, naming no engine.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="pick">The agent and level.</param>
    /// <param name="use">For whom and on what.</param>
    /// <returns>The reason.</returns>
    string Why(SuiteState suite, AgentPick? pick, AgentUse use);

    /// <summary>A level's usage as someone sees it, naming no engine.</summary>
    /// <param name="levelId">The level.</param>
    /// <param name="groups">What it comes down to.</param>
    /// <param name="viewerId">Who looks.</param>
    /// <param name="isAvailable">Whether an engine of it can take their work now.</param>
    /// <param name="inUse">The engine in use.</param>
    /// <returns>The usage.</returns>
    LevelUsage Usage(string levelId, IReadOnlyList<IReadOnlyList<AgentLeaf>> groups, string? viewerId, Func<AgentLeaf, bool>? isAvailable = null, string? inUse = null);

    /// <summary>A level of a suite's usage as someone sees it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="pick">Which.</param>
    /// <param name="use">Who looks and at what.</param>
    /// <param name="inUse">The engine in use.</param>
    /// <returns>The usage.</returns>
    LevelUsage Usage(SuiteState suite, AgentPick pick, AgentUse use, string? inUse = null);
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
    public (AgentData Agent, AgentLevel Level)? Level(SuiteState suite, AgentPick? pick)
        => pick is not null && Find(suite, pick.AgentId) is { } agent && agent.Levels.FirstOrDefault(level => level.Id == pick.LevelId) is { } level
            ? (agent, level)
            : null;

    /// <inheritdoc />
    public bool IsOpen(SuiteState suite, string agentId)
        => suite.Data.Agents.Any(agent => agent.Id == agentId) || (suite.Data.Added.GetValueOrDefault(agentId)?.IsShared == true && Find(suite, agentId) is not null);

    /// <inheritdoc />
    public bool MayPut(SuiteState suite, string userId, string agentId)
        => IsOpen(suite, agentId) || Find(suite, agentId)?.OwnerId == userId;

    /// <inheritdoc />
    public bool MayPrompt(SuiteState suite, ChangeData change, AgentPick pick, string userId)
        => Find(suite, pick.AgentId) is null
            || MayPut(suite, userId, pick.AgentId)
            || (change.Agent?.AgentId == pick.AgentId && (change.OthersCanUse ?? suite.Data.Added.GetValueOrDefault(pick.AgentId)?.OthersCanUse == true));

    /// <inheritdoc />
    public AgentPick? Default(SuiteState suite, ProductData? product)
        => (suite.Data.IsSingle ? null : product?.DefaultAgent) is { } own && Level(suite, own) is not null ? own : suite.Data.DefaultAgent;

    /// <inheritdoc />
    public AgentPick? Of(SuiteState suite, ChangeData change)
        => change.Agent ?? Default(suite, suite.Products.Find(change.ProductId));

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<AgentPick>> Job(SuiteState suite, SuiteJobKind kind, ProductData? product)
    {
        List<IReadOnlyList<AgentPick>> named = [.. suite.Data.JobPicks.GetValueOrDefault(kind)?.Where(group => group.Count > 0) ?? []];
        return named.Count > 0 ? named : Default(suite, product) is { } usual ? [[usual]] : [];
    }

    /// <inheritdoc />
    public string Name(SuiteState suite, AgentPick? pick)
        => pick is null ? "No agent" : Level(suite, pick) is { } found ? $"{found.Agent.Name} · {found.Level.Name}" : "A removed agent";

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(SuiteState suite, AgentPick pick)
    {
        if (Level(suite, pick) is not { } found)
        {
            return [];
        }

        return found.Agent.OwnerId.Length == 0
            ? OfSuite(suite, found.Agent, found.Level, [])
            : OfPerson(found.Agent, found.Level, found.Agent, false, null, []);
    }

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<AgentLeaf>> Leaves(AgentData agent, AgentLevel level)
        => OfPerson(agent, level, agent, false, null, []);

    /// <inheritdoc />
    public bool IsAvailable(SuiteState suite, AgentPick pick, AgentUse use)
        => Leaves(suite, pick).Any(group => group.Any(leaf => IsAvailable(suite, leaf, use)));

    /// <inheritdoc />
    public bool HasRoom(SuiteState suite, AgentPick pick, AgentUse use)
        => Leaves(suite, pick).Any(group => group.Any(leaf => IsFree(suite, leaf, use)));

    public Assignment? Choose(SuiteState suite, AgentPick pick, AgentUse use, AgentTarget? keep = null)
    {
        IReadOnlyList<IReadOnlyList<AgentLeaf>> groups = Leaves(suite, pick);
        AgentLeaf? chosen = keep is null ? null : groups.SelectMany(group => group)
            .FirstOrDefault(leaf => leaf.Engine.Id == keep.EngineId && leaf.Model == keep.Model && leaf.Effort == keep.Effort && IsFree(suite, leaf, use));
        for (int index = 0; chosen is null && index < groups.Count; index++)
        {
            chosen = Next(suite, groups[index], $"{pick.AgentId}/{pick.LevelId}/{index}", leaf => IsFree(suite, leaf, use));
        }

        return chosen is null ? null : new() { Pick = pick, Name = Name(suite, pick), Leaf = chosen, IsOwn = IsOwn(chosen, use.UserId) };
    }

    /// <inheritdoc />
    public Assignment? Choose(SuiteState suite, IReadOnlyList<IReadOnlyList<AgentPick>> groups, AgentUse use, string turns)
    {
        for (int index = 0; index < groups.Count; index++)
        {
            if (Next(suite, groups[index], $"{turns}/{index}", pick => HasRoom(suite, pick, use)) is { } pick)
            {
                return Choose(suite, pick, use);
            }
        }

        return null;
    }

    /// <inheritdoc />
    public string Why(SuiteState suite, AgentPick? pick, AgentUse use)
    {
        if (pick is null)
        {
            return "No agent is set.";
        }

        if (Level(suite, pick) is null)
        {
            return "Its agent is gone. Choose another.";
        }

        List<AgentLeaf> leaves = [.. Leaves(suite, pick).SelectMany(group => group)];
        if (leaves.Count == 0)
        {
            return "Waiting: nothing is set up in its level.";
        }

        List<AgentLeaf> allowed = [.. leaves.Where(leaf => May(suite, leaf, use))];
        return allowed.Count == 0 ? "Waiting: its agent may not be used here."
            : use.IsScript ? "Waiting for a runner of the Release agent."
            : allowed.Any(leaf => engines.IsReady(leaf.Engine) && limits.IsOver(leaf.Engine, IsOwn(leaf, use.UserId), leaf.Model)) ? "Waiting: at the usage limit."
            : allowed.All(leaf => leaf.Engine.IsUnready) ? "Waiting: its agent needs signing in or a key."
            : allowed.Any(leaf => engines.IsReady(leaf.Engine) && IsFull(leaf)) ? "Waiting: at the session limit."
            : "Waiting for a runner.";
    }

    /// <inheritdoc />
    public LevelUsage Usage(string levelId, IReadOnlyList<IReadOnlyList<AgentLeaf>> groups, string? viewerId, Func<AgentLeaf, bool>? isAvailable = null, string? inUse = null)
    {
        bool Available(AgentLeaf leaf)
            => isAvailable?.Invoke(leaf) ?? (engines.IsReady(leaf.Engine) && !limits.IsOver(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model));

        List<AgentLeaf> leaves = [.. groups.SelectMany(group => group)];
        bool any = leaves.Any(Available);
        List<AgentLeaf> over = any ? [] : [.. leaves.Where(leaf => engines.IsReady(leaf.Engine) && limits.IsOver(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model))];
        ImageUse? image = leaves.Select(leaf => leaf.Image).FirstOrDefault(use => use is not null);
        ImageEngineData? images = engines.FindImages(image?.ImageEngineId);
        return new()
        {
            LevelId = levelId,
            Groups = [.. groups.Select(group => new UsageGroup
            {
                Engines = [.. group.GroupBy(leaf => leaf.Engine.Id).Select(targets =>
                {
                    AgentLeaf leaf = targets.First();
                    IReadOnlyList<UsageWindow> windows = limits.View(leaf.Engine, IsOwn(leaf, viewerId));
                    return new UsageEngine
                    {
                        // A secondary limit is shown with a level only when one of its models is the level's.
                        Windows = [.. windows.Where(window => targets.Any(target => limits.Covers(target.Engine, window, target.Model)))],
                        IsUnlimited = windows.Count == 0 && (leaf.Engine.HasKey || leaf.Engine.Provider is not (ProviderKind.Claude or ProviderKind.Codex)),
                        IsInUse = leaf.Engine.Id == inUse,
                        IsAvailable = targets.Any(Available),
                    };
                })],
            })],
            IsAvailable = any,
            IsAtLimit = over.Count > 0,
            LimitedBy = LimitedBy(over, viewerId),
            Resets = over.Select(leaf => limits.RoomAt(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model)).Min(),
            Images = images is null ? null : limits.View(images, images.OwnerId == viewerId),
        };
    }

    /// <inheritdoc />
    public LevelUsage Usage(SuiteState suite, AgentPick pick, AgentUse use, string? inUse = null)
        => Usage(pick.LevelId, Leaves(suite, pick), use.UserId, leaf => IsAvailable(suite, leaf, use), inUse);

    // Named only when nothing but secondary limits hold the level.
    private string? LimitedBy(IReadOnlyList<AgentLeaf> over, string? viewerId)
    {
        List<string?> holding = [.. over.Select(leaf => limits.Holding(leaf.Engine, IsOwn(leaf, viewerId), leaf.Model))];
        return holding.Count > 0 && holding.All(scope => scope is not null) ? string.Join(", ", holding.Distinct()) : null;
    }

    private bool IsOwn(AgentLeaf leaf, string? userId)
        => leaf.Engine.OwnerId == userId;

    private bool IsAvailable(SuiteState suite, AgentLeaf leaf, AgentUse use)
        => May(suite, leaf, use) && (use.IsScript
            ? engines.IsReachable(leaf.Engine)
            : engines.IsReady(leaf.Engine) && !limits.IsOver(leaf.Engine, IsOwn(leaf, use.UserId), leaf.Model));

    private bool IsFree(SuiteState suite, AgentLeaf leaf, AgentUse use)
        => IsAvailable(suite, leaf, use) && (use.IsAside || use.IsScript || !IsFull(leaf));

    // Work that alters files is a session, in whichever suite it runs.
    private bool IsFull(AgentLeaf leaf)
    {
        if (leaf.Engine.MaxSessions is null && leaf.Levels.All(level => level.Max is null))
        {
            return false;
        }

        List<JobData> running = [.. store.Suites.SelectMany(suite => suite.Jobs).Where(job => job.Kind is JobKind.Work or JobKind.Merge or JobKind.Update or JobKind.Fix)];
        return (leaf.Engine.MaxSessions is { } most && running.Count(job => job.EngineId == leaf.Engine.Id) >= most)
            || leaf.Levels.Any(level => level.Max is { } max && running.Count(job => job.LevelIds.Contains(level.Id)) >= max);
    }

    private bool May(SuiteState suite, AgentLeaf leaf, AgentUse use)
        => access.Actual(() =>
        {
            // Another's agent is used only where its owner is a Host, and through a suite agent or job only a Host of the suite.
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

    private IReadOnlyList<IReadOnlyList<AgentLeaf>> OfSuite(SuiteState suite, AgentData agent, AgentLevel level, HashSet<(string, string)> path)
        => Flatten(agent, level, path, target =>
        {
            if (target.AgentId is not { } agentId || Find(suite, agentId) is not { } other || other.Levels.FirstOrDefault(item => item.Id == target.LevelId) is not { } named)
            {
                return [];
            }

            if (other.OwnerId.Length == 0)
            {
                return OfSuite(suite, other, named, path);
            }

            return suite.Data.Added[agentId].IsShared ? OfPerson(other, named, other, true, null, path) : [];
        });

    private IReadOnlyList<IReadOnlyList<AgentLeaf>> OfPerson(AgentData agent, AgentLevel level, AgentData entry, bool isViaSuite, ImageUse? image, HashSet<(string, string)> path)
    {
        // What a level borrows takes its images from it, unless the level names its own.
        image ??= engines.FindImages(level.ImageEngineId) is { } images && images.OwnerId == agent.OwnerId
            ? new() { ImageEngineId = images.Id, Model = level.ImageModel, Quality = level.ImageQuality }
            : null;
        return Flatten(agent, level, path, target =>
        {
            if (target.EngineId is { } engineId)
            {
                return engines.Find(engineId) is { } engine && engine.OwnerId == agent.OwnerId
                    ? [[new AgentLeaf { Engine = engine, Model = target.Model, Effort = target.Effort, Entry = entry, IsViaSuite = isViaSuite, Image = image }]]
                    : [];
            }

            return store.Global.Agents.Find(target.AgentId) is { } other && other.OwnerId == agent.OwnerId && other.Levels.FirstOrDefault(item => item.Id == target.LevelId) is { } named
                ? OfPerson(other, named, entry, isViaSuite, image, path)
                : [];
        });
    }

    // A level named in a group brings its first group into it, and its further groups follow that one.
    private IReadOnlyList<IReadOnlyList<AgentLeaf>> Flatten(AgentData agent, AgentLevel level, HashSet<(string, string)> path, Func<AgentTarget, IReadOnlyList<IReadOnlyList<AgentLeaf>>> resolve)
    {
        if (!path.Add((agent.Id, level.Id)))
        {
            return [];
        }

        List<IReadOnlyList<AgentLeaf>> groups = [];
        foreach (IReadOnlyList<AgentTarget> group in level.Groups)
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

        path.Remove((agent.Id, level.Id));
        return [.. groups.Select(group => (IReadOnlyList<AgentLeaf>)[.. group.Select(leaf => leaf with { Levels = [(level.Id, level.MaxSessions), .. leaf.Levels] })])];
    }
}
