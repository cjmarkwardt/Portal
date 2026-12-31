namespace Markwardt.Portal.Api;

/// <summary>
/// A role an account holds.
/// </summary>
public sealed record HeldRoleView
{
    /// <summary>Gets the module, or nothing for the portal's own.</summary>
    public required string Module { get; init; }

    /// <summary>Gets the identifier of the role.</summary>
    public required string Id { get; init; }
}
