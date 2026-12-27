namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Whether future minor lines of a major line get an instruction.
/// </summary>
public sealed record MajorRule
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The major line.</summary>
    public required int Major { get; init; }

    /// <summary>Switched on or off.</summary>
    public required bool On { get; init; }
}
