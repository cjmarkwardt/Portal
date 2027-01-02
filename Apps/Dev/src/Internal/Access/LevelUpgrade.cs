namespace Markwardt.Portal.Dev;

/// <summary>
/// Makes agents of the levels agents had, and has everything that named a level name its agent. Personal agents and each
/// suite are saved apart and carried over apart, in any order and however long after each other: which agent a level
/// became follows from the two alone, and the agent keeps what it was.
/// </summary>
internal interface ILevelUpgrade
{
    /// <summary>Carries the personal agents over; does nothing to those that are.</summary>
    /// <param name="global">What is kept for all of Dev.</param>
    void Apply(GlobalState global);

    /// <summary>Carries a suite over, once, after the personal agents.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="global">What is kept for all of Dev, which is only read.</param>
    void Apply(SuiteState suite, GlobalState global);
}

/// <inheritdoc />
internal sealed class LevelUpgrade : ILevelUpgrade
{
    /// <summary>Gets the version of a suite's agents once it is carried over.</summary>
    public static int Version { get; } = 2;

    private readonly int longestName = 80;

    /// <inheritdoc />
    public void Apply(GlobalState global)
    {
        List<AgentData> old = [.. global.Agents.Where(agent => agent.Levels.Count > 0).OrderBy(agent => agent.Id, StringComparer.Ordinal)];
        if (old.Count == 0)
        {
            return;
        }

        Dictionary<LevelPick, string> ids = Index(old.Concat(global.Agents.Peek()));
        foreach (IGrouping<string, AgentData> owned in old.GroupBy(agent => agent.OwnerId))
        {
            HashSet<string> names = new(global.Agents.Peek().Where(agent => agent.OwnerId == owned.Key).Select(agent => agent.Name), StringComparer.OrdinalIgnoreCase);
            foreach (AgentData made in owned.ToList().SelectMany(agent => Split(agent, ids, names)).ToList())
            {
                global.Agents.Add(made);
            }
        }
    }

    /// <inheritdoc />
    public void Apply(SuiteState suite, GlobalState global)
    {
        SuiteData data = suite.Data;
        if (data.AgentsVersion >= Version)
        {
            return;
        }

        Dictionary<LevelPick, string> ids = Index(data.Agents.Concat(global.Agents.Peek()));
        HashSet<string> names = new(data.Agents.Select(agent => agent.Name), StringComparer.OrdinalIgnoreCase);
        data.Agents.AddRange(data.Agents.ToList().SelectMany(agent => Split(agent, ids, names)).ToList());

        // Each agent a level of an added one became is as it was: there, and shared as far.
        ILookup<string, string> made = global.Agents.Peek().Where(agent => agent.Origin is not null).ToLookup(agent => agent.Origin!.AgentId, agent => agent.Id);
        foreach ((string agentId, AddedData added) in data.Added.ToList())
        {
            foreach (string id in made[agentId])
            {
                data.Added.TryAdd(id, added with { });
            }
        }

        Dictionary<string, string> titles = data.Agents.Concat(global.Agents.Peek()).DistinctBy(agent => agent.Id).ToDictionary(agent => agent.Id, agent => agent.Name);
        Defaults(suite, ids);
        foreach (CycleData cycle in suite.Products.Where(product => product.Cycles.Count > 0).SelectMany(product => product.Cycles))
        {
            cycle.AgentIds = [.. cycle.Picks.Where(group => group.Count > 0).Select(group => group.Select(pick => Follow(pick, ids)).Distinct().ToList())];
            cycle.Picks = [];
        }

        foreach (ChangeData change in suite.Changes.Where(change => change.Agent is not null))
        {
            change.AgentId = Follow(change.Agent!, ids);
            change.Agent = null;
        }

        foreach (ChatData chat in suite.Chats.Where(chat => chat.Agent is not null))
        {
            chat.AgentId = Follow(chat.Agent!, ids);
            chat.Agent = null;
        }

        ILookup<string, string> byLevel = ids.ToLookup(item => item.Key.LevelId, item => item.Value);
        foreach (JobData job in suite.Jobs)
        {
            string? agentId = job.Agent is { } pick ? Follow(pick, ids) : null;
            job.AgentIds = [.. job.LevelIds.Select(level => level == job.Agent?.LevelId ? agentId : byLevel[level].FirstOrDefault()).OfType<string>().Distinct()];
            job.AgentId = agentId;
            job.AgentName = agentId is not null && titles.TryGetValue(agentId, out string? title) ? title : job.AgentName;
            job.Agent = null;
            job.LevelIds = [];
        }

        data.Turns = Turns(data.Turns, ids);
        data.AgentsVersion = Version;
    }

    private string Made(LevelPick pick)
        => Ids.Hash($"{pick.AgentId}/{pick.LevelId}")[..32];

    // What is gone follows too, to an agent there is none of.
    private string Follow(LevelPick pick, Dictionary<LevelPick, string> ids)
        => ids.TryGetValue(pick, out string? id) ? id : Made(pick);

    // The level selected when an agent was picked stays that agent, by which most name it.
    private string UsualOf(AgentData agent)
        => agent.Levels.Any(level => level.Id == agent.DefaultLevelId) ? agent.DefaultLevelId : agent.Levels[0].Id;

    private Dictionary<LevelPick, string> Index(IEnumerable<AgentData> agents)
    {
        Dictionary<LevelPick, string> ids = [];
        foreach (AgentData agent in agents)
        {
            if (agent.Origin is { } origin)
            {
                ids.TryAdd(origin, agent.Id);
            }

            foreach (LevelData level in agent.Levels)
            {
                LevelPick pick = new() { AgentId = agent.Id, LevelId = level.Id };
                ids.TryAdd(pick, level.Id == UsualOf(agent) ? agent.Id : Made(pick));
            }
        }

        return ids;
    }

    // Turns the agent into its default level, and gives the agents its other levels become.
    private List<AgentData> Split(AgentData agent, Dictionary<LevelPick, string> ids, HashSet<string> names)
    {
        List<AgentData> made = [];
        if (agent.Levels.Count == 0)
        {
            return made;
        }

        string usual = UsualOf(agent);
        List<LevelData> levels = agent.Levels;
        foreach (LevelData level in levels)
        {
            LevelPick origin = new() { AgentId = agent.Id, LevelId = level.Id };
            bool isUsual = level.Id == usual;
            AgentData to = isUsual ? agent : new() { Id = Made(origin), OwnerId = agent.OwnerId, Name = Named($"{agent.Name} {level.Name}", names) };
            to.Origin = origin;
            to.ImageEngineId = level.ImageEngineId;
            to.ImageModel = level.ImageModel;
            to.ImageQuality = level.ImageQuality;
            to.MaxSessions = level.MaxSessions;
            to.Groups = [.. level.Groups
                .Select(group => (IReadOnlyList<AgentTarget>)[.. group.Select(target => Target(target, ids)).OfType<AgentTarget>().Distinct()])
                .Where(group => group.Count > 0)];
            if (!isUsual)
            {
                made.Add(to);
            }
        }

        agent.Levels = [];
        agent.DefaultLevelId = "";
        return made;
    }

    // One that names a level that is gone was passed over, and goes.
    private AgentTarget? Target(LevelTarget target, Dictionary<LevelPick, string> ids)
        => target.EngineId is not null ? new() { EngineId = target.EngineId, Model = target.Model, Effort = target.Effort }
            : target is { AgentId: { } agentId, LevelId: { } levelId } && ids.TryGetValue(new() { AgentId = agentId, LevelId = levelId }, out string? id) ? new() { AgentId = id }
            : null;

    private string Named(string name, HashSet<string> names)
    {
        string called = name.Length <= longestName ? name : name[..longestName].TrimEnd();
        for (int number = 2; !names.Add(called); number++)
        {
            string end = $" {number}";
            called = $"{(name.Length + end.Length <= longestName ? name : name[..(longestName - end.Length)].TrimEnd())}{end}";
        }

        return called;
    }

    private void Defaults(SuiteState suite, Dictionary<LevelPick, string> ids)
    {
        SuiteData data = suite.Data;

        // A default that is gone was passed over, or kept everything waiting, and is left out.
        void Set(Dictionary<DefaultUse, List<List<string>>> defaults, DefaultUse use, IEnumerable<IEnumerable<LevelPick>> picks)
        {
            List<List<string>> groups = [.. picks.Select(group => group.Select(pick => ids.GetValueOrDefault(pick)).OfType<string>().Distinct().ToList()).Where(group => group.Count > 0)];
            if (groups.Count > 0)
            {
                defaults[use] = groups;
            }
        }

        if (data.DefaultAgent is { } usual)
        {
            Set(data.Defaults, DefaultUse.NewChanges, [[usual]]);
        }

        foreach ((SuiteJobKind kind, List<List<LevelPick>> picks) in data.JobPicks)
        {
            Set(data.Defaults, Use(kind), picks);
        }

        data.DefaultAgent = null;
        data.JobPicks = [];
        foreach (ProductData product in suite.Products.Where(product => product.DefaultAgent is not null))
        {
            Set(product.Defaults, DefaultUse.NewChanges, [[product.DefaultAgent!]]);
            product.DefaultAgent = null;
        }
    }

    private Dictionary<string, int> Turns(Dictionary<string, int> turns, Dictionary<LevelPick, string> ids)
    {
        Dictionary<string, int> carried = [];
        foreach ((string key, int turn) in turns)
        {
            string[] parts = key.Split('/');
            string? now = parts switch
            {
                ["cycle", _, _] => key,
                ["job", nameof(SuiteJobKind.Release), { } group] => $"{DefaultUse.Releases}/{group}",
                [{ } job, { } group] when Enum.TryParse(job, out SuiteJobKind kind) => $"{Use(kind)}/{group}",
                [{ } agentId, { } levelId, { } group] when ids.TryGetValue(new() { AgentId = agentId, LevelId = levelId }, out string? id) => $"{id}/{group}",
                _ => null,
            };
            if (now is not null)
            {
                carried[now] = turn;
            }
        }

        return carried;
    }

    private DefaultUse Use(SuiteJobKind kind)
        => kind switch
        {
            SuiteJobKind.Merge => DefaultUse.Merges,
            SuiteJobKind.Release => DefaultUse.Releases,
            SuiteJobKind.Titles => DefaultUse.TitlesAndLabels,
            SuiteJobKind.LabelSuggestions => DefaultUse.LabelSuggestions,
            _ => DefaultUse.Help,
        };
}
