namespace Markwardt.Portal.Dev;

/// <summary>A side chat of a change or a line, or the planner of a mission.</summary>
internal sealed record ChatData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The change it is about, empty for one of a line.</summary>
    public string ChangeId { get; set; } = "";

    /// <summary>The line it is about, or null for one of a change.</summary>
    public string? LineId { get; set; }

    /// <summary>The cycle it is the planner of, under whose identifier it is kept.</summary>
    public string? CycleId { get; set; }

    /// <summary>Who started it.</summary>
    public string OwnerId { get; set; } = "";

    /// <summary>Whether others see it, which once so stays.</summary>
    public bool IsShared { get; set; }

    /// <summary>What was asked and answered, oldest first.</summary>
    public List<ChatEntryData> Entries { get; set; } = [];

    /// <summary>The job that answers, which is over once there is no such job.</summary>
    public string? JobId { get; set; }

    /// <summary>For whom its last question waits for an agent that was paused, or null while none does.</summary>
    public string? DueFor { get; set; }

    /// <summary>Why the last question was not answered.</summary>
    public string? Problem { get; set; }

    /// <summary>The agent it is kept on, or null for the default.</summary>
    public string? AgentId { get; set; }

    /// <summary>The agent and level it was kept on when agents had levels, only read to carry it over.</summary>
    public LevelPick? Agent { get; set; }

    /// <summary>For each engine that has a conversation of it, the last entry it saw.</summary>
    public Dictionary<string, string> Sessions { get; set; } = new();

    /// <summary>The runners that keep a conversation of it.</summary>
    public HashSet<string> RunnerIds { get; set; } = [];

    /// <summary>When each who asked last saw it.</summary>
    public Dictionary<string, DateTimeOffset> Seen { get; set; } = new();

    /// <summary>Whether someone is shown it: everyone who may run AI work on the change, or for a private one its owner alone.</summary>
    /// <param name="userId">Who looks.</param>
    /// <returns>Whether so.</returns>
    public bool IsSeenBy(string? userId)
        => IsShared || OwnerId == userId;

    /// <summary>Whether it holds an answer someone waits for, having started it or asked in it, and has not seen.</summary>
    /// <param name="userId">Who.</param>
    /// <returns>Whether so.</returns>
    public bool IsUnreadBy(string userId)
        => IsSeenBy(userId)
            && Entries.LastOrDefault(entry => entry.IsAnswer) is { } answer
            && (!Seen.TryGetValue(userId, out DateTimeOffset seen) || seen < answer.Time)
            && (OwnerId == userId || Entries.Any(entry => !entry.IsAnswer && entry.AuthorId == userId));
}
