namespace Markwardt.Portal.Api;

/// <summary>
/// Signing in with a passkey.
/// </summary>
public sealed record PasskeySignInRequest
{
    /// <summary>Gets the answer.</summary>
    public required PasskeyAnswer Passkey { get; init; }

    /// <summary>Gets the page to go on to.</summary>
    public string? Return { get; init; }
}
