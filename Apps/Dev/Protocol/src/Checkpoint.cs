namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Commits the change's copy as it is.
/// </summary>
public sealed record Checkpoint : IRequest<CheckpointResult>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The change's title.</summary>
    public required string Title { get; init; }

    /// <summary>Who is credited.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];
}
