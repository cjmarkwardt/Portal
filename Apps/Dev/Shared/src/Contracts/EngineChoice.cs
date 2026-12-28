namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An engine a change can be prompted with.
/// </summary>
public sealed record EngineChoice
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>Whether it runs on a user's computer.</summary>
    public bool IsLocal { get; init; } = false;

    /// <summary>What is allowed.</summary>
    public IReadOnlyList<ModelOption> Models { get; init; } = [];

    /// <summary>The model it runs when none is chosen, or null for its first.</summary>
    public string? DefaultModel { get; init; }

    /// <summary>The effort it runs at when none is chosen, or null for medium.</summary>
    public string? DefaultEffort { get; init; }
}
