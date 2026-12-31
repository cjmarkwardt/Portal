namespace Markwardt.Portal;

/// <summary>
/// A role an account holds: one of the portal's own, or one a module declares.
/// </summary>
/// <param name="Module">The module, or nothing for the portal's own.</param>
/// <param name="Id">The identifier of the role.</param>
internal sealed record HeldRole(string Module, string Id)
{
    /// <summary>Gets the role that can do anything.</summary>
    public static HeldRole Admin { get; } = new(string.Empty, "admin");

    /// <summary>Gets the role that gives and removes checkmarks.</summary>
    public static HeldRole Verifier { get; } = new(string.Empty, "verifier");
}
