namespace Markwardt.Portal.Dev;

/// <summary>A change cycle.</summary>
internal sealed record CycleData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The line.</summary>
    public string LineId { get; set; } = "";

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The prompt.</summary>
    public string Text { get; set; } = "";

    /// <summary>Minutes between changes.</summary>
    public int IntervalMinutes { get; set; }

    /// <summary>How many at most.</summary>
    public int? MaxRuns { get; set; }

    /// <summary>Changes made.</summary>
    public int Runs { get; set; }

    /// <summary>Complete by themselves.</summary>
    public bool AutoComplete { get; set; }

    /// <summary>Merge by themselves.</summary>
    public bool AutoMerge { get; set; }

    /// <summary>Paused.</summary>
    public bool IsPaused { get; set; }

    /// <summary>Why it stopped.</summary>
    public string? Problem { get; set; }

    /// <summary>Whose authority it has.</summary>
    public string UserId { get; set; } = "";

    /// <summary>Gets or sets the role its owner had when they set it up.</summary>
    public Role Role { get; set; }

    /// <summary>When last started.</summary>
    public DateTimeOffset? LastStart { get; set; }

    /// <summary>The last change made.</summary>
    public string? LastChangeId { get; set; }

    /// <summary>Gets or sets the agents and levels that take turns and fall back.</summary>
    public List<List<AgentPick>> Picks { get; set; } = [];
}
