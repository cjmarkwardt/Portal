namespace Markwardt.Portal.Dev;

/// <summary>A change cycle, which users know as a mission: its settings and what its next pick goes by.</summary>
internal sealed record CycleData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>What its address names it by, or 0 until it is carried over.</summary>
    public int Number { get; set; }

    /// <summary>The line.</summary>
    public string LineId { get; set; } = "";

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>How many of its changes it keeps working.</summary>
    public int AtOnce { get; set; } = 1;

    /// <summary>How many of its changes may be unmerged before it picks no more.</summary>
    public int? MaxUnmerged { get; set; }

    /// <summary>The prompt from before cycles had a planner, only read to carry it over.</summary>
    public string Text { get; set; } = "";

    /// <summary>Minutes between picks.</summary>
    public int IntervalMinutes { get; set; }

    /// <summary>How many at most.</summary>
    public int? MaxRuns { get; set; }

    /// <summary>Changes made.</summary>
    public int Runs { get; set; }

    /// <summary>Complete by themselves.</summary>
    public bool AutoComplete { get; set; }

    /// <summary>Merge by themselves.</summary>
    public bool AutoMerge { get; set; }

    /// <summary>About how many minutes lie between the reports of the AI on its changes, 0 for none.</summary>
    public int StatusMinutes { get; set; } = 20;

    /// <summary>Whether the AI first says what it understood of a prompt on its changes.</summary>
    public bool ConfirmsPrompts { get; set; }

    /// <summary>Paused.</summary>
    public bool IsPaused { get; set; }

    /// <summary>Why it is paused, with people as marks.</summary>
    public string? PauseReason { get; set; }

    /// <summary>Why it stopped when cycles had an owner, only read to carry it over.</summary>
    public string? Problem { get; set; }

    /// <summary>Whose authority it had when cycles had an owner, only read to carry it over.</summary>
    public string UserId { get; set; } = "";

    /// <summary>Gets or sets the role that owner had, only read to carry it over.</summary>
    public Role Role { get; set; }

    /// <summary>When it last picked.</summary>
    public DateTimeOffset? LastStart { get; set; }

    /// <summary>The last change made when a cycle made one at a time, only kept until it is carried over.</summary>
    public string? LastChangeId { get; set; }

    /// <summary>Gets or sets the shared agents, in groups that take turns and fall back. Empty for the default.</summary>
    public List<List<string>> AgentIds { get; set; } = [];

    /// <summary>Gets or sets the agents and levels from when agents had levels, only read to carry them over.</summary>
    public List<List<LevelPick>> Picks { get; set; } = [];
}
