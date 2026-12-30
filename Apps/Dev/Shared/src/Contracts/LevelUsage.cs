namespace Markwardt.Portal.Dev.Shared;

/// <summary>What is shown of a level's usage wherever the level appears.</summary>
public sealed record LevelUsage
{
    /// <summary>The level.</summary>
    public required string LevelId { get; init; }

    /// <summary>The groups, the first always shown and the rest behind an icon.</summary>
    public IReadOnlyList<UsageGroup> Groups { get; init; } = [];

    /// <summary>Whether work could start at it now.</summary>
    public bool IsAvailable { get; init; } = false;

    /// <summary>Whether nothing is available because of limits.</summary>
    public bool IsAtLimit { get; init; } = false;

    /// <summary>The secondary limit that alone leaves it at its limit.</summary>
    public string? LimitedBy { get; init; }

    /// <summary>The earliest reset, when at limit.</summary>
    public DateTimeOffset? Resets { get; init; }

    /// <summary>The use of the image engine's limit, when it has one.</summary>
    public UsageWindow? Images { get; init; }
}
