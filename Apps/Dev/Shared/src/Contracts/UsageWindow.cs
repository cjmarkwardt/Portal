namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Use of a subscription window or a token budget.
/// </summary>
public sealed record UsageWindow
{
    /// <summary>The window.</summary>
    public required string Name { get; init; }

    /// <summary>How much is used.</summary>
    public required double Percent { get; init; }

    /// <summary>When it resets.</summary>
    public DateTimeOffset? Resets { get; init; }

    /// <summary>How long it lasts, which says how much of it has passed.</summary>
    public TimeSpan? Length { get; init; }
}
