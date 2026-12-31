namespace Markwardt.Portal.Api;

/// <summary>
/// A module of the portal.
/// </summary>
public sealed record ModuleRow
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the host name.</summary>
    public required string Address { get; init; }

    /// <summary>Gets the address.</summary>
    public required string Url { get; init; }

    /// <summary>Gets what it is doing.</summary>
    public required string State { get; init; }

    /// <summary>Gets what last went wrong.</summary>
    public string? Error { get; init; }
}
