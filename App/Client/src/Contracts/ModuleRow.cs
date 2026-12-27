namespace Markwardt.Portal.Api;

/// <summary>
/// An installed module.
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

    /// <summary>Gets the version.</summary>
    public required string Version { get; init; }

    /// <summary>Gets the newer version on offer.</summary>
    public string? Update { get; init; }

    /// <summary>Gets the version that waits.</summary>
    public string? Pending { get; init; }

    /// <summary>Gets what last went wrong.</summary>
    public string? Error { get; init; }
}
