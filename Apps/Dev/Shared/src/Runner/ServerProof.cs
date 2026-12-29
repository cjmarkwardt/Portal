namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The HMAC-SHA256 of a nonce with the hash of a token as its key.
/// </summary>
public sealed record ServerProof
{
    /// <summary>The HMAC, in lowercase hexadecimal.</summary>
    public required string Proof { get; init; }
}
