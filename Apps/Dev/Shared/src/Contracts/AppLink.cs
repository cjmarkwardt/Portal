namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A module of the portal the viewer may open.
/// </summary>
public sealed record AppLink
{
    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Its address.</summary>
    public required string Url { get; init; }
}
