namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A state of a product's files; set one of LineId, ChangeId and Commit, or a change's line with its ChangeId.
/// </summary>
public sealed record TreeRef
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>A line's newest state, which with a ChangeId stands in for a change that has nothing recorded.</summary>
    public string? LineId { get; init; }

    /// <summary>A change's checkpoint, or the commit it starts from.</summary>
    public string? ChangeId { get; init; }

    /// <summary>A commit.</summary>
    public string? Commit { get; init; }
}
