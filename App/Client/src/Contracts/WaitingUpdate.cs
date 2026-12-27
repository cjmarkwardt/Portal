namespace Markwardt.Portal.Api;

/// <summary>
/// An update that waits for a restart.
/// </summary>
public sealed record WaitingUpdate
{
    /// <summary>Gets what is updated and to which version.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the module, or none for the portal.</summary>
    public string? Module { get; init; }
}
