namespace Markwardt.Portal.Api;

/// <summary>
/// Who someone signed in is, shown by the password or a passkey.
/// </summary>
public sealed record PasswordRequest
{
    /// <summary>Gets the password.</summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Gets the answer of a passkey, in place of the password.</summary>
    public PasskeyAnswer? Passkey { get; init; }
}
