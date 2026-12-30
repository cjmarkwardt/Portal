namespace Markwardt.Portal.Dev;

/// <summary>A release or an attempt at one.</summary>
internal sealed record ReleaseData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>The line.</summary>
    public string LineId { get; set; } = "";

    /// <summary>The version.</summary>
    public string Version { get; set; } = "";

    /// <summary>First number.</summary>
    public int First { get; set; }

    /// <summary>Second number.</summary>
    public int Second { get; set; }

    /// <summary>Third number.</summary>
    public int Third { get; set; }

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Where the build is.</summary>
    public RunState State { get; set; }

    /// <summary>Retired.</summary>
    public bool IsRetired { get; set; }

    /// <summary>Whether it was ever made.</summary>
    public bool IsPublished { get; set; }

    /// <summary>The commit.</summary>
    public string? Commit { get; set; }

    /// <summary>Notes.</summary>
    public string Notes { get; set; } = "";

    /// <summary>The AI's summary.</summary>
    public string Highlights { get; set; } = "";

    /// <summary>Changes.</summary>
    public List<string> ChangeIds { get; set; } = [];

    /// <summary>Files.</summary>
    public List<WorkerFile> Files { get; set; } = [];

    /// <summary>Linked versions.</summary>
    public List<VersionLink> Links { get; set; } = [];

    /// <summary>Releases built against.</summary>
    public List<string> BuiltAgainst { get; set; } = [];

    /// <summary>Why it failed.</summary>
    public string? Failure { get; set; }

    /// <summary>What was printed.</summary>
    public string Output { get; set; } = "";

    /// <summary>Who made it.</summary>
    public string UserId { get; set; } = "";

    /// <summary>The build under way.</summary>
    public string? JobId { get; set; }

    /// <summary>Whether the build under way makes a retired release again.</summary>
    public bool IsRebuilding { get; set; }

    /// <summary>Gets or sets what is being done to make it.</summary>
    public ReleaseStage Stage { get; set; }

    /// <summary>Gets or sets the end of the output of a check that failed, which the AI is to fix.</summary>
    public string? Problem { get; set; }

    /// <summary>Gets or sets the commit of the line the fix started from.</summary>
    public string? FixHead { get; set; }

    /// <summary>Gets or sets the commit that holds what the AI has fixed.</summary>
    public string? FixCommit { get; set; }

    /// <summary>Gets or sets how many times the AI has tried to fix it.</summary>
    public int Fixes { get; set; }

    /// <summary>Gets or sets what the AI said of its fixes.</summary>
    public List<string> Said { get; set; } = [];

    /// <summary>Gets or sets the runners that keep files of its fix.</summary>
    public HashSet<string> RunnerIds { get; set; } = [];
}
