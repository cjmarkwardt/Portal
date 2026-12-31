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

    /// <summary>Gets the display name, which is empty until one is chosen.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the password hash, or <see langword="null" /> until one is chosen.</summary>
    public string? PasswordHash { get; init; }

    /// <summary>Gets a value indicating whether an administrator disabled the account.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets a value indicating whether an administrator or verifier confirmed the account is who it says.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether the account may not sign in until its email address is confirmed.</summary>
    public bool IsUnconfirmed { get; init; }

    /// <summary>
    /// Gets a value indicating whether the account signs in although nothing ever showed its address to be its
    /// owner's, such as one made while confirmation was off.
    /// </summary>
    public bool IsUnproven { get; init; }

    /// <summary>Gets the version of the uploaded avatar, or <see langword="null" /> when there is none.</summary>
    public string? AvatarVersion { get; init; }

    /// <summary>Gets a value indicating whether the user can sign in.</summary>
    public bool IsActive => !IsDisabled && !IsUnconfirmed && PasswordHash is not null;

    /// <summary>Gets a value indicating whether the email address was shown to be the account's.</summary>
    public bool IsConfirmed => !IsUnconfirmed && !IsUnproven;
}
