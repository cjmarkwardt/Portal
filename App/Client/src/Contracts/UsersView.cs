namespace Markwardt.Portal.Api;

/// <summary>
/// The accounts.
/// </summary>
public sealed record UsersView
{
    /// <summary>Gets the accounts.</summary>
    public required IReadOnlyList<UserRow> Users { get; init; }
}
