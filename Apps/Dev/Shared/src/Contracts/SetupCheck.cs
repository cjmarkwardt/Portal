namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// One requirement of isolation.
/// </summary>
public sealed record SetupCheck
{
    /// <summary>What is needed.</summary>
    public required string Name { get; init; }

    /// <summary>Whether it is there.</summary>
    public required bool IsMet { get; init; }

    /// <summary>What is wrong.</summary>
    public string? Detail { get; init; }
}
