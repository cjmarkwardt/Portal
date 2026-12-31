namespace Markwardt.Portal.Tests;

/// <summary>
/// A passkey in software: it answers the portal's challenges as a browser and an authenticator would, and can be told
/// to answer wrongly.
/// </summary>
internal sealed class Authenticator(string origin) : IDisposable
{
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly byte[] id = RandomNumberGenerator.GetBytes(32);

    private string user = string.Empty;

    public string Origin { get; set; } = origin;

    public string Site { get; set; } = "portal.test";

    /// <summary>Gets or sets a value indicating whether it says it asked who holds it, such as by a fingerprint.</summary>
    public bool VerifiesUser { get; set; } = true;

    /// <summary>Gets the identifier as the portal's API names it.</summary>
    public string Id => Convert.ToHexString(id);

    public PasskeyAnswer Create(PasskeyChallenge challenge)
    {
        using JsonDocument options = JsonDocument.Parse(challenge.Options);
        user = options.RootElement.GetProperty("user").GetProperty("id").GetString()!;
        byte[] client = Client("webauthn.create", options.RootElement.GetProperty("challenge").GetString()!);
        ECParameters open = key.ExportParameters(false);

        // Which authenticator it is, the credential and its public key as COSE writes one.
        byte[] data = [.. Data(0x40), .. new byte[16], 0, (byte)id.Length, .. id, 0xA5, 0x01, 0x02, 0x03, 0x26, 0x20, 0x01, 0x21, 0x58, 0x20, .. open.Q.X!, 0x22, 0x58, 0x20, .. open.Q.Y!];
        byte[] attestation = [0xA3, 0x63, .. "fmt"u8, 0x64, .. "none"u8, 0x67, .. "attStmt"u8, 0xA0, 0x68, .. "authData"u8, 0x58, (byte)data.Length, .. data];
        return Answer(challenge, new { clientDataJSON = Text(client), attestationObject = Text(attestation), transports = new[] { "internal" } });
    }

    public PasskeyAnswer Sign(PasskeyChallenge challenge)
    {
        using JsonDocument options = JsonDocument.Parse(challenge.Options);
        byte[] client = Client("webauthn.get", options.RootElement.GetProperty("challenge").GetString()!);
        byte[] data = Data(0);
        byte[] signed = key.SignData([.. data, .. SHA256.HashData(client)], HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        return Answer(challenge, new { clientDataJSON = Text(client), authenticatorData = Text(data), signature = Text(signed), userHandle = user });
    }

    public void Dispose()
        => key.Dispose();

    private byte[] Client(string type, string challenge)
        => JsonSerializer.SerializeToUtf8Bytes(new { type, challenge, origin = Origin, crossOrigin = false });

    private byte[] Data(byte more)
        => [.. SHA256.HashData(Encoding.UTF8.GetBytes(Site)), (byte)(0x01 | (VerifiesUser ? 0x04 : 0) | more), 0, 0, 0, 0];

    private PasskeyAnswer Answer(PasskeyChallenge challenge, object response)
        => new()
        {
            State = challenge.State,
            Credential = JsonSerializer.Serialize(new { id = Text(id), rawId = Text(id), type = "public-key", clientExtensionResults = new { }, response }),
        };

    private string Text(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
