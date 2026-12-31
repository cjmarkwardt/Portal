namespace Markwardt.Portal.Api;

/// <summary>
/// Deleting an account: who asks, shown by the password or a passkey, and what goes.
/// </summary>
public sealed record DeleteAccountRequest
{
    /// <summary>Gets the password.</summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Gets the answer of a passkey, in place of the password.</summary>
    public PasskeyAnswer? Passkey { get; init; }

    /// <summary>Gets a value indicating whether what the account wrote goes too.</summary>
    public bool WithContent { get; init; }
}
