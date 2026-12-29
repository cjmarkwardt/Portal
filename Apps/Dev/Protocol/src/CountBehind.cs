namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Counts, for changes of a line, how many changes were merged into it that they do not have.
/// </summary>
public sealed record CountBehind : IRequest<BehindCounts>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The changes.</summary>
    public required IReadOnlyList<string> ChangeIds { get; init; }
}
