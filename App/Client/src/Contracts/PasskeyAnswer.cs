namespace Markwardt.Portal.Api;

/// <summary>
/// What a browser made of a passkey request.
/// </summary>
public sealed record PasskeyAnswer
{
    /// <summary>Gets the name of the request.</summary>
    public required string State { get; init; }

    /// <summary>Gets the credential, as WebAuthn writes it.</summary>
    public required string Credential { get; init; }
}
