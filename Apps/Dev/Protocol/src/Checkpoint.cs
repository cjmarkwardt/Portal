namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Commits the change's copy as it is, or tells what is recorded of a change with none.
/// </summary>
public sealed record Checkpoint : IRequest<CheckpointResult>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>
    /// The change's line. Given for a change with no copy, as on the server, whose checkpoint is then what is recorded.
    /// </summary>
    public string? LineId { get; init; }

    /// <summary>The change's title.</summary>
    public required string Title { get; init; }

    /// <summary>
    /// Work is still going on in the copy, which is left untouched: the commit holds its files as they are and is
    /// beside the change's own.
    /// </summary>
    public bool IsUnderWay { get; init; }

    /// <summary>Who is credited.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];
}
