namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Creates a suite, with the viewer as owner.
/// </summary>
public sealed record CreateSuite : IRequest<IdResult>
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The identifier for its address, or empty for a generated one.</summary>
    public string UrlId { get; init; } = "";

    /// <summary>The folder to store it in.</summary>
    public required string Location { get; init; }

    /// <summary>The folder backups go to, or empty for none.</summary>
    public string BackupLocation { get; init; } = "";

    /// <summary>Agents of the viewer's own that the suite starts with, the first of them its default where they are shared.</summary>
    public IReadOnlyList<string> AgentIds { get; init; } = [];

    /// <summary>Whether those agents are shared with the suite, rather than kept to the changes of the viewer.</summary>
    public bool ShareAgents { get; init; } = true;

    /// <summary>The level that does the suite's releases, of one of <see cref="AgentIds" /> that is shared, or null for its default.</summary>
    public AgentPick? ReleaseAgent { get; init; }

    /// <summary>
    /// The product of a single product suite, or null for a suite that holds several. A suite whose product cannot be
    /// imported is not kept.
    /// </summary>
    public FirstProduct? Single { get; init; }
}
