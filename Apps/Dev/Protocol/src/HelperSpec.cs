namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A helper the AI may hand tasks to by name.
/// </summary>
public sealed record HelperSpec
{
    /// <summary>The name, unique among the helpers given: letters, digits, hyphens and underscores.</summary>
    public required string Name { get; init; }

    /// <summary>What to use it for.</summary>
    public required string Purpose { get; init; }

    /// <summary>The engine it runs on.</summary>
    public required EngineSpec Engine { get; init; }
}
