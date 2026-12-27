namespace Markwardt.Portal.Api;

/// <summary>
/// A module a user may open.
/// </summary>
public sealed record ModuleLink
{
    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the address.</summary>
    public required string Url { get; init; }

    /// <summary>Gets the description.</summary>
    public string Description { get; init; } = string.Empty;
}
