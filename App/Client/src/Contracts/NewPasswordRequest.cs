namespace Markwardt.Portal.Api;

/// <summary>
/// A password chosen through a link or in the account.
/// </summary>
public sealed record NewPasswordRequest
{
    /// <summary>Gets the token of the link.</summary>
    public string? Token { get; init; }

    /// <summary>Gets the current password.</summary>
    public string? Current { get; init; }

    /// <summary>Gets the answer of a passkey, in place of the current password.</summary>
    public PasskeyAnswer? Passkey { get; init; }

    /// <summary>Gets the new password.</summary>
    public required string Password { get; init; }

    /// <summary>Gets the new password once more.</summary>
    public required string Again { get; init; }
}
