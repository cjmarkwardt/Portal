namespace Markwardt.Portal.Api;

/// <summary>
/// Logging in with a passkey.
/// </summary>
public sealed record PasskeySignInRequest
{
    /// <summary>Gets the answer.</summary>
    public required PasskeyAnswer Passkey { get; init; }
}
