namespace Markwardt.Portal.Api;

/// <summary>
/// What a browser is asked to do with a passkey.
/// </summary>
public sealed record PasskeyChallenge
{
    /// <summary>Gets what names the request when answering it.</summary>
    public required string State { get; init; }

    /// <summary>Gets the options for the browser, as WebAuthn writes them.</summary>
    public required string Options { get; init; }
}
