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
}
