namespace Markwardt.Portal.Dev;

/// <summary>What pages show, as topics that <see cref="IVersions" /> keeps a number for, and which of them a write touches.</summary>
internal interface ITopics
{
    /// <summary>The topics a write touches, none where it only alters what no page shows.</summary>
    /// <param name="suite">The suite it is in, or null for what is kept for all of Dev.</param>
    /// <param name="write">The write.</param>
    /// <returns>The topics.</returns>
    IEnumerable<string> Of(SuiteState? suite, DocumentWrite write);
}

/// <inheritdoc />
internal sealed class Topics : ITopics
{
    // Telling apart what shows takes reading a document twice, which a large one is not worth.
    private readonly int readLimit = 256 * 1024;

    // Addresses, counts and turns change with nearly every request or job, and no page shows them.
    private readonly string[] unshownOfSuites = ["usedAddresses", "posts", "notified", "turns"];

    // Longer than a runner that is there goes without being noted.
    private readonly TimeSpan gone = TimeSpan.FromMinutes(15);

    private readonly string[] unshownOfProducts = ["nextNumber", "nextCycle"];

    // Whoever edits a prompt says so again every few seconds.
    private readonly string[] unshownOfChanges = ["lockedUntil"];

    // What someone has seen only shows in lists.
    private readonly string[] unshownOnChanges = ["lockedUntil", "seen"];

    private readonly string[] unshownOfRunners = ["taken"];

    // When a runner was last heard only shows on the page of runners.
    private readonly string[] unshownByRunners = ["taken", "lastSeen"];

    private readonly string[] shownOfJobs = ["pausing", "restart", "kind"];

    private readonly string[] shownOfChats = ["entries", "seen", "isShared"];

    private readonly string[] shownOfCycles = ["picks", "pickJobId", "failedIds", "retryAt", "problem"];

    private readonly string[] shownOfMeta = ["backupHours"];

    /// <summary>The list of suites, with what each is and may be opened by.</summary>
    public static string Suites { get; } = "suites";

    /// <summary>Agents, image engines and the names of runners.</summary>
    public static string Agents { get; } = "agents";

    /// <summary>What a list of a suite shows: everything but runs and the progress of work.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <returns>The topic.</returns>
    public static string Suite(string suiteId)
        => $"suite:{suiteId}";

    /// <summary>A suite's own record with its products, lines and imports.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <returns>The topic.</returns>
    public static string Settings(string suiteId)
        => $"settings:{suiteId}";

    /// <summary>A suite's releases.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <returns>The topic.</returns>
    public static string Releases(string suiteId)
        => $"releases:{suiteId}";

    /// <summary>The changes of a product as lists show them.</summary>
    /// <param name="productId">The product.</param>
    /// <returns>The topic.</returns>
    public static string Changes(string productId)
        => $"changes:{productId}";

    /// <summary>A change with its work and what its page names of others.</summary>
    /// <param name="changeId">The change.</param>
    /// <returns>The topic.</returns>
    public static string Change(string changeId)
        => $"change:{changeId}";

    /// <summary>The side chats of a change or a line.</summary>
    /// <param name="aboutId">The change or line.</param>
    /// <returns>The topic.</returns>
    public static string Chats(string aboutId)
        => $"chats:{aboutId}";

    /// <summary>A cycle with its planner and discussion.</summary>
    /// <param name="cycleId">The cycle.</param>
    /// <returns>The topic.</returns>
    public static string Cycle(string cycleId)
        => $"cycle:{cycleId}";

    /// <summary>The journals of a suite and of what is in it.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <returns>The topic.</returns>
    public static string Journals(string suiteId)
        => $"journals:{suiteId}";

    /// <summary>A run of an action.</summary>
    /// <param name="runId">The run.</param>
    /// <returns>The topic.</returns>
    public static string Run(string runId)
        => $"run:{runId}";

    /// <summary>Someone's help chat in a suite.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="userId">Whose.</param>
    /// <returns>The topic.</returns>
    public static string Help(string suiteId, string userId)
        => $"help:{suiteId}:{userId}";

    /// <summary>An engine with its usage.</summary>
    /// <param name="engineId">The engine.</param>
    /// <returns>The topic.</returns>
    public static string Engine(string engineId)
        => $"engine:{engineId}";

    /// <summary>What belongs to a person: engines, agents, names of runners and access tokens.</summary>
    /// <param name="userId">The person.</param>
    /// <returns>The topic.</returns>
    public static string Own(string userId)
        => $"own:{userId}";

    /// <inheritdoc />
    public IEnumerable<string> Of(SuiteState? suite, DocumentWrite write)
        => suite is null ? OfAll(write) : OfSuite(suite, write);

    private IEnumerable<string> OfAll(DocumentWrite write)
        => write.Item switch
        {
            SuiteEntry or DeletedSuiteData or DeletedAccountData => [Suites],
            EngineData engine => [Engine(engine.Id), Own(engine.OwnerId ?? "")],
            ImageEngineData engine => [Agents, Own(engine.OwnerId)],
            AgentData agent => [Agents, Own(agent.OwnerId)],
            RunnerData runner => !Shows(write, unshownOfRunners) ? [] : IsBack(write) || Shows(write, unshownByRunners) ? [Agents, Own(runner.UserId)] : [Own(runner.UserId)],
            RunnerNameData name => [Agents, Own(name.Id.Split('/')[0])],
            GitTokenData token => [Own(token.UserId)],
            MetaData => Alters(write, shownOfMeta) ? [Suites] : [],

            // Bookkeeping of the queues is nothing anyone looks at.
            _ => [],
        };

    private IEnumerable<string> OfSuite(SuiteState suite, DocumentWrite write)
        => write.Item switch
        {
            SuiteData => Shows(write, unshownOfSuites) ? Whole(suite) : [],
            ProductData => Shows(write, unshownOfProducts) ? Whole(suite) : [],
            LineData or ImportData => Whole(suite),
            ChangeData change => OfChange(suite, change, write),
            ReleaseData => [Releases(suite.Id), Suite(suite.Id)],
            RunData run => [Run(run.Id)],
            JobData job => OfJob(suite, job, write),
            HelpData help => [Help(suite.Id, help.Id)],
            ChatData chat => OfChat(suite, chat, write),
            NoteData => [Journals(suite.Id)],
            CycleRunData run => Alters(write, shownOfCycles) ? [Cycle(run.Id), Suite(suite.Id), Changes(run.ProductId)] : [Cycle(run.Id)],
            _ => [],
        };

    private IEnumerable<string> Whole(SuiteState suite)
        => [Suites, Suite(suite.Id), Settings(suite.Id)];

    private IEnumerable<string> OfChange(SuiteState suite, ChangeData change, DocumentWrite write)
    {
        if (!Shows(write, unshownOfChanges))
        {
            return [];
        }

        HashSet<string> topics = [Suite(suite.Id), Changes(change.ProductId)];
        if (Shows(write, unshownOnChanges))
        {
            topics.Add(Change(change.Id));
            HashSet<string> above = Above(suite, change);
            string family = change.OriginalId ?? change.Id;
            foreach (ChangeData other in suite.Changes.Peek().Where(other => other.Id != change.Id && Names(other, change, above, family)))
            {
                topics.Add(Change(other.Id));
                topics.Add(Changes(other.ProductId));
            }
        }

        return topics;
    }

    // What a change waits on, through others too: the page of each lists all that follows from it.
    private HashSet<string> Above(SuiteState suite, ChangeData change)
    {
        HashSet<string> above = [];
        Queue<ChangeData> left = new([change]);
        Dictionary<string, ChangeData>? all = null;
        while (left.TryDequeue(out ChangeData? next))
        {
            foreach (DependencyData dependency in next.Dependencies.Where(dependency => above.Add(dependency.ChangeId)))
            {
                all ??= suite.Changes.Peek().ToDictionary(item => item.Id);
                if (all.GetValueOrDefault(dependency.ChangeId) is { } on)
                {
                    left.Enqueue(on);
                }
            }
        }

        return above;
    }

    // Whether the page of one change says something of another: as what it waits on or what waits on it, as its original
    // or replica, ahead of it in the merge queue, or altering the same binary file.
    private bool Names(ChangeData change, ChangeData other, HashSet<string> above, string family)
        => above.Contains(change.Id)
            || change.Dependencies.Any(dependency => dependency.ChangeId == other.Id)
            || change.DuplicateOf == other.Id
            || (change.OriginalId ?? change.Id) == family
            || (change.State == ChangeState.Merging && change.LineId == other.LineId)
            || (change.BinaryPaths.Count > 0 && change.ProductId == other.ProductId && change.BinaryPaths.Intersect(other.BinaryPaths).Any());

    // Lists only tell whether it holds an answer not seen yet.
    private IEnumerable<string> OfChat(SuiteState suite, ChatData chat, DocumentWrite write)
    {
        if (chat.CycleId is { } cycleId)
        {
            return [Cycle(cycleId)];
        }

        string aboutId = chat.LineId ?? chat.ChangeId;
        string? productId = !Alters(write, shownOfChats) ? null
            : suite.Lines.Peek().FirstOrDefault(line => line.Id == chat.LineId)?.ProductId ?? suite.Changes.Peek().FirstOrDefault(change => change.Id == chat.ChangeId)?.ProductId;
        return productId is null ? [Chats(aboutId)] : [Chats(aboutId), Suite(suite.Id), Changes(productId)];
    }

    private IEnumerable<string> OfJob(SuiteState suite, JobData job, DocumentWrite write)
    {
        if (job.CycleId is { } cycleId)
        {
            yield return Cycle(cycleId);
            yield break;
        }

        if (job.Kind == JobKind.Chat)
        {
            yield return Chats(job.LineId ?? job.ChangeId);
            yield break;
        }

        if (suite.Changes.Peek().FirstOrDefault(change => change.Id == job.ChangeId) is { } change)
        {
            yield return Change(change.Id);

            // Lists only tell whether it is being paused or updated.
            if (Alters(write, shownOfJobs))
            {
                yield return Suite(suite.Id);
                yield return Changes(change.ProductId);
            }
        }

        if (job.ReleaseId is not null)
        {
            yield return Releases(suite.Id);
        }
    }

    // Whether a runner was heard again after being gone, which is when its agents can be used again.
    private bool IsBack(DocumentWrite write)
        => write.Before is not null && write.Json is not null
            && JsonNode.Parse(write.Json)?["lastSeen"]?.GetValue<DateTimeOffset>() - JsonNode.Parse(write.Before)?["lastSeen"]?.GetValue<DateTimeOffset>() > gone;

    // Whether anything differs but the properties named, wherever in the document they are.
    private bool Shows(DocumentWrite write, string[] unshown)
    {
        if (write.Before is null || write.Json is null || write.Json.Length > readLimit)
        {
            return true;
        }

        JsonNode before = JsonNode.Parse(write.Before)!;
        JsonNode after = JsonNode.Parse(write.Json)!;
        Strip(before, unshown);
        Strip(after, unshown);
        return !JsonNode.DeepEquals(before, after);
    }

    // Whether one of the properties named differs.
    private bool Alters(DocumentWrite write, string[] shown)
    {
        if (write.Before is null || write.Json is null)
        {
            return true;
        }

        JsonNode before = JsonNode.Parse(write.Before)!;
        JsonNode after = JsonNode.Parse(write.Json)!;
        return shown.Any(name => !JsonNode.DeepEquals(before[name], after[name]));
    }

    private void Strip(JsonNode? node, string[] names)
    {
        if (node is JsonObject item)
        {
            foreach (string name in names)
            {
                item.Remove(name);
            }

            foreach ((string _, JsonNode? inner) in item)
            {
                Strip(inner, names);
            }
        }
        else if (node is JsonArray list)
        {
            foreach (JsonNode? inner in list)
            {
                Strip(inner, names);
            }
        }
    }
}
