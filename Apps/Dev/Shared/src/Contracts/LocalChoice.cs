namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// One of the viewer's local engines that can be added to a suite.
/// </summary>
public sealed record LocalChoice
{
    /// <summary>The engine.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Its provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The name of the computer it is on.</summary>
    public required string Runner { get; init; }
}
