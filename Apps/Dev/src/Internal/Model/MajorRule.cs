namespace Markwardt.Portal.Dev;

/// <summary>
/// Whether future minor lines of a major line got an instruction item, kept of items from before instructions were by kind of work.
/// </summary>
internal sealed record MajorRule
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The major line.</summary>
    public required int Major { get; init; }

    /// <summary>Switched on or off.</summary>
    public required bool On { get; init; }
}
