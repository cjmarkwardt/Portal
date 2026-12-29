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

    /// <summary>
    /// The product of a single product suite, or null for a suite that holds several. A suite whose product cannot be
    /// imported is not kept.
    /// </summary>
    public FirstProduct? Single { get; init; }
}
