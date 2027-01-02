namespace Markwardt.Portal.Dev.Shared;

/// <summary>An engine a personal agent can point at.</summary>
public sealed record EngineChoice
{
    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Its provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The runner it is on.</summary>
    public required string RunnerName { get; init; }

    /// <summary>Whether the runner is there.</summary>
    public bool IsOnline { get; init; } = false;

    /// <summary>What the provider lists, as the runner last read it.</summary>
    public IReadOnlyList<ModelOption> Models { get; init; } = [];

    /// <summary>The model each general choice comes to there, as far as it is known.</summary>
    public IReadOnlyDictionary<string, string> General { get; init; } = new Dictionary<string, string>();
}
