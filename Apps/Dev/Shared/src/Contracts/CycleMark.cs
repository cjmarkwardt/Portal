namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The mission a change is of.
/// </summary>
public sealed record CycleMark
{
    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>Whether it is running or waiting.</summary>
    public bool IsActive { get; init; } = false;
}
