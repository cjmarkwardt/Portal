namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The changes of a line, by how far they are.
/// </summary>
public sealed record LineChanges
{
    /// <summary>Reported and not yet opened.</summary>
    public IReadOnlyList<ChangeSummary> Reports { get; init; } = [];

    /// <summary>Open.</summary>
    public IReadOnlyList<ChangeSummary> Open { get; init; } = [];

    /// <summary>Working, paused or failed.</summary>
    public IReadOnlyList<ChangeSummary> InProgress { get; init; } = [];

    /// <summary>Ready.</summary>
    public IReadOnlyList<ChangeSummary> Ready { get; init; } = [];

    /// <summary>Complete and merging.</summary>
    public IReadOnlyList<ChangeSummary> Complete { get; init; } = [];

    /// <summary>Merged, not released.</summary>
    public IReadOnlyList<ChangeSummary> Unreleased { get; init; } = [];
}
