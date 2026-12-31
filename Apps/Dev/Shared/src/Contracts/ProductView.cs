namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A product's page.
/// </summary>
public sealed record ProductView
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>What its address names it by.</summary>
    public required string UrlId { get; init; }

    /// <summary>Whether the viewer may change the URL ID.</summary>
    public bool CanSetUrlId { get; init; } = false;

    /// <summary>
    /// Whether its suite is a single product suite. The product that is not retired is then what the suite shows.
    /// </summary>
    public bool IsSingle { get; init; } = false;

    /// <summary>The folder its files are in wherever they are used, for those who see the files.</summary>
    public string? Folder { get; init; }

    /// <summary>The kind.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>Whether in use.</summary>
    public required LifeState State { get; init; }

    /// <summary>What the viewer may do on it.</summary>
    public IReadOnlyList<string> Can { get; init; } = [];

    /// <summary>Who sees it, or null for the suite's.</summary>
    public Visibility? Visibility { get; init; }

    /// <summary>Who gets its source, or null for the suite's.</summary>
    public Source? Source { get; init; }

    /// <summary>Who sees the suite's products.</summary>
    public Visibility SuiteVisibility { get; init; }

    /// <summary>Who gets the source of the suite's products.</summary>
    public Source SuiteSource { get; init; }

    /// <summary>Its own limit of reports a day, or null for the suite's.</summary>
    public int? ReportLimit { get; init; }

    /// <summary>Its own limit of comments a day, or null for the suite's.</summary>
    public int? CommentLimit { get; init; }

    /// <summary>Its own time to compaction in days, or null for the suite's.</summary>
    public int? CompactDays { get; init; }

    /// <summary>The suite's limit of reports a day.</summary>
    public int SuiteReportLimit { get; init; }

    /// <summary>The suite's limit of comments a day.</summary>
    public int SuiteCommentLimit { get; init; }

    /// <summary>The suite's time to compaction in days.</summary>
    public int SuiteCompactDays { get; init; }

    /// <summary>Whether the viewer is a member of the suite.</summary>
    public bool IsMember { get; init; } = false;

    /// <summary>Its lines, newest first.</summary>
    public IReadOnlyList<LineSummary> Lines { get; init; } = [];

    /// <summary>Its releases, newest first.</summary>
    public IReadOnlyList<ReleaseSummary> Releases { get; init; } = [];

    /// <summary>Its change cycles.</summary>
    public IReadOnlyList<CycleInfo> Cycles { get; init; } = [];

    /// <summary>Download tokens, for those who manage releases.</summary>
    public IReadOnlyList<DownloadToken> Tokens { get; init; } = [];

    /// <summary>Secrets, for those who manage actions.</summary>
    public IReadOnlyList<SecretInfo> Secrets { get; init; } = [];

    /// <summary>The release API of the product.</summary>
    public required string ApiUrl { get; init; }

    /// <summary>The major number a new major line would get.</summary>
    public int NextMajor { get; init; } = 0;

    /// <summary>The agents the viewer may give a cycle.</summary>
    public IReadOnlyList<AgentChoice> Agents { get; init; } = [];

    /// <summary>What a cycle without agents of its own uses.</summary>
    public AgentPick? DefaultAgent { get; init; }

    /// <summary>For others, that no agent is set up.</summary>
    public bool HasNoAgent { get; init; } = false;
}
