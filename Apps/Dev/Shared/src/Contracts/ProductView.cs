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

    /// <summary>The lowest role that gets the source, or null for the suite's.</summary>
    public Role? SourceRole { get; init; }

    /// <summary>Whether everyone gets its releases, or null for the suite's.</summary>
    public bool? IsPublic { get; init; }

    /// <summary>The suite's lowest role that gets the source.</summary>
    public Role SuiteSourceRole { get; init; } = Role.Developer;

    /// <summary>Whether the suite's releases are for everyone.</summary>
    public bool SuiteIsPublic { get; init; } = false;

    /// <summary>Whether any signed-in user acts as a Reporter on it, or null for the suite's.</summary>
    public bool? IsOpen { get; init; }

    /// <summary>Whether they do on the suite's products that say nothing else.</summary>
    public bool SuiteIsOpen { get; init; } = false;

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

    /// <summary>For Hosts of a single product suite, what is still missing for AI work.</summary>
    public IReadOnlyList<SetupItem> Setup { get; init; } = [];

    /// <summary>For others, that no agent is set up.</summary>
    public bool HasNoAgent { get; init; } = false;
}
