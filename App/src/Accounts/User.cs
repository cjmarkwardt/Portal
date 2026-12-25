namespace Markwardt.Portal;

/// <summary>
/// A portal account.
/// </summary>
internal sealed record User
{
    /// <summary>Gets the permanent identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the email address the user signs in with.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the password hash, or <see langword="null" /> until an invite is accepted.</summary>
    public string? PasswordHash { get; init; }

    /// <summary>Gets a value indicating whether the user may not sign in.</summary>
    public bool IsDisabled { get; init; }
}
