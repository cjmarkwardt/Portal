namespace Markwardt.Portal;

/// <summary>
/// Random secrets, of which only the hash is ever stored.
/// </summary>
internal static class Secrets
{
    /// <summary>Makes a new secret that is safe in addresses and cookies.</summary>
    public static string New()
        => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>Hashes a secret for storing or looking up.</summary>
    public static string Hash(string secret)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
