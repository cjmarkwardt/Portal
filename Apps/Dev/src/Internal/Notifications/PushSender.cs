namespace Markwardt.Portal.Dev;

/// <summary>Browser push messages: VAPID (RFC 8292) and message encryption (RFC 8291).</summary>
internal interface IPushSender
{
    /// <summary>Makes a private key for signing.</summary>
    /// <returns>The key in PKCS 8, as Base64.</returns>
    string CreateKey();

    /// <summary>The public key browsers subscribe with.</summary>
    /// <param name="key">The private key.</param>
    /// <returns>The uncompressed point as URL-safe Base64.</returns>
    string PublicKey(string key);

    /// <summary>Encrypts a payload for a browser.</summary>
    /// <param name="payload">What to send.</param>
    /// <param name="p256dh">The browser's key.</param>
    /// <param name="auth">The browser's secret.</param>
    /// <returns>The body of the message.</returns>
    ReadOnlyMemory<byte> Encrypt(ReadOnlySpan<byte> payload, string p256dh, string auth);

    /// <summary>The signed authorization of a message.</summary>
    /// <param name="endpoint">Where it goes.</param>
    /// <param name="key">The private key.</param>
    /// <param name="subject">Whom the push service may contact.</param>
    /// <returns>The Authorization header.</returns>
    string Authorization(Uri endpoint, string key, string subject);

    /// <summary>Sends a message.</summary>
    /// <param name="subscription">The browser.</param>
    /// <param name="payload">What to send.</param>
    /// <param name="key">The private key.</param>
    /// <param name="subject">Whom the push service may contact.</param>
    /// <param name="cancellation">Cancels the send.</param>
    /// <returns>Whether the subscription is gone for good.</returns>
    Task<bool> Send(SubscriptionData subscription, ReadOnlyMemory<byte> payload, string key, string subject, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IPushSender" />
/// <param name="time">The clock.</param>
internal sealed class PushSender(TimeProvider time) : IPushSender, IDisposable
{
    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        ConnectCallback = async (context, cancellation) =>
        {
            // The browser names the address, so it may not lead into the server's own networks.
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellation);
            IPAddress address = addresses.FirstOrDefault(IsPublic) ?? throw new HttpRequestException("The push address is not on the internet.");
            Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellation);
                return new NetworkStream(socket, true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    })
    {
        Timeout = TimeSpan.FromSeconds(15),
    };

    /// <inheritdoc />
    public string CreateKey()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Convert.ToBase64String(key.ExportPkcs8PrivateKey());
    }

    /// <inheritdoc />
    public string PublicKey(string key)
    {
        using ECDsa signer = Signer(key);
        return Ids.Base64(Point(signer.ExportParameters(false).Q));
    }

    /// <inheritdoc />
    public ReadOnlyMemory<byte> Encrypt(ReadOnlySpan<byte> payload, string p256dh, string auth)
    {
        byte[] browser = Ids.FromBase64(p256dh);
        if (browser.Length != 65 || browser[0] != 4)
        {
            throw new CryptographicException("The browser's key is not a point of the curve.");
        }

        using ECDiffieHellman other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = browser[1..33], Y = browser[33..] } });
        using ECDiffieHellman own = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] ownPoint = Point(own.ExportParameters(false).Q);
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] shared = own.DeriveKeyFromHmac(other.PublicKey, HashAlgorithmName.SHA256, Ids.FromBase64(auth));
        byte[] keyInfo = [.. "WebPush: info\0"u8, .. browser, .. ownPoint, 1];
        byte[] material = HMACSHA256.HashData(shared, keyInfo);
        byte[] prk = HMACSHA256.HashData(salt, material);
        byte[] contentInfo = [.. "Content-Encoding: aes128gcm\0"u8, 1];
        byte[] nonceInfo = [.. "Content-Encoding: nonce\0"u8, 1];
        byte[] contentKey = HMACSHA256.HashData(prk, contentInfo)[..16];
        byte[] nonce = HMACSHA256.HashData(prk, nonceInfo)[..12];

        byte[] plain = [.. payload, 2];
        byte[] body = new byte[16 + 4 + 1 + ownPoint.Length + plain.Length + 16];
        salt.CopyTo(body, 0);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(16), 4096);
        body[20] = (byte)ownPoint.Length;
        ownPoint.CopyTo(body, 21);
        using AesGcm aes = new(contentKey, 16);
        aes.Encrypt(nonce, plain, body.AsSpan(86, plain.Length), body.AsSpan(86 + plain.Length, 16));
        return body;
    }

    /// <inheritdoc />
    public string Authorization(Uri endpoint, string key, string subject)
    {
        using ECDsa signer = Signer(key);
        string header = Ids.Base64(Encoding.UTF8.GetBytes("""{"typ":"JWT","alg":"ES256"}"""));
        string claims = Ids.Base64(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["aud"] = endpoint.GetLeftPart(UriPartial.Authority),
            ["exp"] = time.GetUtcNow().AddHours(12).ToUnixTimeSeconds(),
            ["sub"] = subject,
        }));
        string signature = Ids.Base64(signer.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256));
        return $"vapid t={header}.{claims}.{signature}, k={Ids.Base64(Point(signer.ExportParameters(false).Q))}";
    }

    /// <inheritdoc />
    public async Task<bool> Send(SubscriptionData subscription, ReadOnlyMemory<byte> payload, string key, string subject, CancellationToken cancellation = default)
    {
        Uri endpoint = new(subscription.Endpoint);
        using HttpRequestMessage request = new(HttpMethod.Post, endpoint);
        request.Content = new ReadOnlyMemoryContent(Encrypt(payload.Span, subscription.P256dh, subscription.Auth));
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("TTL", "86400");
        request.Headers.TryAddWithoutValidation("Authorization", Authorization(endpoint, key, subject));
        using HttpResponseMessage response = await client.SendAsync(request, cancellation);
        return response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone;
    }

    /// <inheritdoc />
    public void Dispose()
        => client.Dispose();

    private static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal
            || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[16];
        address.TryWriteBytes(bytes, out int length);
        return length != 4 || !(bytes[0] is 0 or 10 or 127 or >= 224
            || (bytes[0] == 100 && bytes[1] is >= 64 and < 128)
            || (bytes[0] == 169 && bytes[1] == 254)
            || (bytes[0] == 172 && bytes[1] is >= 16 and < 32)
            || (bytes[0] == 192 && bytes[1] == 168));
    }

    private ECDsa Signer(string key)
    {
        ECDsa signer = ECDsa.Create();
        signer.ImportPkcs8PrivateKey(Convert.FromBase64String(key), out _);
        return signer;
    }

    private byte[] Point(ECPoint point)
        => [4, .. point.X!, .. point.Y!];
}
