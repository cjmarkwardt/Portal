namespace Markwardt.Portal.Api;

/// <summary>
/// A new Space.
/// </summary>
public sealed record SpaceRequest
{
    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the folder.</summary>
    public required string Path { get; init; }
}
