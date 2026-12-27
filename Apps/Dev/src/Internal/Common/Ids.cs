namespace Markwardt.Portal.Dev;

/// <summary>Identifiers, secrets and hashes.</summary>
internal static class Ids
{
    /// <summary>A new identifier, unique across everything.</summary>
    /// <returns>The identifier.</returns>
    public static string New()
        => Guid.NewGuid().ToString("N");

    /// <summary>A new secret.</summary>
    /// <returns>The secret, safe in URLs.</returns>
    public static string Secret()
        => Base64(RandomNumberGenerator.GetBytes(32));

    /// <summary>The hash secrets are stored as.</summary>
    /// <param name="secret">The secret.</param>
    /// <returns>SHA-256 in hexadecimal.</returns>
    public static string Hash(string secret)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>Base64 for URLs, without padding.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The text.</returns>
    public static string Base64(ReadOnlySpan<byte> data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Reads Base64 of either alphabet, with or without padding.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes.</returns>
    public static byte[] FromBase64(string text)
    {
        string plain = text.TrimEnd('=').Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(plain.PadRight((plain.Length + 3) / 4 * 4, '='));
    }
}
