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

    /// <summary>The kind.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>Whether in use.</summary>
    public required LifeState State { get; init; }

    /// <summary>What the viewer may do on it.</summary>
    public IReadOnlyList<string> Can { get; init; } = [];

    /// <summary>Its lines, newest first.</summary>
    public IReadOnlyList<LineSummary> Lines { get; init; } = [];

    /// <summary>Its releases, newest first.</summary>
    public IReadOnlyList<ReleaseSummary> Releases { get; init; } = [];

    /// <summary>Its actions the viewer may see.</summary>
    public IReadOnlyList<ActionInfo> Actions { get; init; } = [];

    /// <summary>Its change cycles.</summary>
    public IReadOnlyList<CycleInfo> Cycles { get; init; } = [];

    /// <summary>Its AI defaults.</summary>
    public required AiDefaults Defaults { get; init; }

    /// <summary>Download tokens, for those who manage releases.</summary>
    public IReadOnlyList<DownloadToken> Tokens { get; init; } = [];

    /// <summary>Secrets, for those who manage actions.</summary>
    public IReadOnlyList<SecretInfo> Secrets { get; init; } = [];

    /// <summary>The release API of the product.</summary>
    public required string ApiUrl { get; init; }

    /// <summary>Single-file scripts that could be actions, for those who manage them.</summary>
    public IReadOnlyList<string> Scripts { get; init; } = [];

    /// <summary>The major number a new major line would get.</summary>
    public int NextMajor { get; init; } = 0;
}
