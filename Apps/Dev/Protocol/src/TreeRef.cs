namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A state of a product's files; set exactly one of LineId, ChangeId and Commit.
/// </summary>
public sealed record TreeRef
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>A line's newest state.</summary>
    public string? LineId { get; init; }

    /// <summary>A change's checkpoint.</summary>
    public string? ChangeId { get; init; }

    /// <summary>A commit.</summary>
    public string? Commit { get; init; }
}
