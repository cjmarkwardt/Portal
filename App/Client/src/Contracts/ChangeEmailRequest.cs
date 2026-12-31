namespace Markwardt.Portal.Api;

/// <summary>
/// Asking to move to another address.
/// </summary>
public sealed record ChangeEmailRequest
{
    /// <summary>Gets the new address.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the password.</summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Gets the answer of a passkey, in place of the password.</summary>
    public PasskeyAnswer? Passkey { get; init; }
}
