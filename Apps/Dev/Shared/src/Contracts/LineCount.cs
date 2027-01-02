namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// How many changes of a line are in a state.
/// </summary>
public sealed record LineCount
{
    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The state.</summary>
    public required ChangeState State { get; init; }

    /// <summary>How many.</summary>
    public required int Count { get; init; }
}
