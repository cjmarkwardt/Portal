namespace Markwardt.Portal.Dev;

/// <summary>A run of an action.</summary>
internal sealed record RunData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>Its name.</summary>
    public string ActionName { get; set; } = "";

    /// <summary>The script's path in the product.</summary>
    public string Script { get; set; } = "";

    /// <summary>Who ran it.</summary>
    public string UserId { get; set; } = "";

    /// <summary>What it ran on.</summary>
    public string Target { get; set; } = "";

    /// <summary>On the server.</summary>
    public bool IsRemote { get; set; }

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Where it is.</summary>
    public RunState State { get; set; }

    /// <summary>When it finished, after which it is soon forgotten.</summary>
    public DateTimeOffset? Ended { get; set; }

    /// <summary>What a runner is doing for it.</summary>
    public string? Activity { get; set; }

    /// <summary>How far that is, in percent.</summary>
    public int? Progress { get; set; }

    /// <summary>Why it failed.</summary>
    public string? Problem { get; set; }

    /// <summary>What it printed.</summary>
    public string Output { get; set; } = "";

    /// <summary>When it last printed something or went on to another step.</summary>
    public DateTimeOffset? PrintedAt { get; set; }

    /// <summary>Whether a local run starts without anything built before.</summary>
    public bool IsClean { get; set; }

    /// <summary>Files handed back.</summary>
    public List<WorkerFile> Files { get; set; } = [];

    /// <summary>The hash of what a runner shows to carry out a local run.</summary>
    public string? TicketHash { get; set; }

    /// <summary>When a runner took it.</summary>
    public DateTimeOffset? Delivered { get; set; }

    /// <summary>When the runner carrying it out was last heard from.</summary>
    public DateTimeOffset? Heard { get; set; }

    /// <summary>Line run on.</summary>
    public string? LineId { get; set; }

    /// <summary>Release run on.</summary>
    public string? ReleaseId { get; set; }

    /// <summary>Change run on.</summary>
    public string? ChangeId { get; set; }
}
