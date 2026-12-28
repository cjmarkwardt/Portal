namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A line of another product a line uses.
/// </summary>
public sealed record UsedLine
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Its name.</summary>
    public required string ProductName { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>Its name.</summary>
    public required string LineName { get; init; }

    /// <summary>The line's address.</summary>
    public required string Address { get; init; }
}
