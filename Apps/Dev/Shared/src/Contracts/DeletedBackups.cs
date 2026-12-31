namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The backups of a deleted suite.
/// </summary>
public sealed record DeletedBackups
{
    /// <summary>The suite.</summary>
    public required string Id { get; init; }

    /// <summary>The suite's name.</summary>
    public required string Name { get; init; }

    /// <summary>When the backups are removed.</summary>
    public required DateTimeOffset Until { get; init; }

    /// <summary>The backups there are, newest first.</summary>
    public IReadOnlyList<string> Backups { get; init; } = [];
}
