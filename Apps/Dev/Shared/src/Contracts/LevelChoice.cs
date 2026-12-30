namespace Markwardt.Portal.Dev.Shared;

/// <summary>A level that can be picked.</summary>
public sealed record LevelChoice
{
    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Its usage.</summary>
    public required LevelUsage Usage { get; init; }
}
