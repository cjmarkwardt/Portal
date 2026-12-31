namespace Markwardt.Portal.Tests.Unit;

public sealed class PushSenderTests
{
    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2607:f8b0::1", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.20.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("ff02::1", false)]
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("2002:a00:1::", false)]
    public void PushGoesOnlyToTheInternet(string address, bool allowed)
        => Assert.Equal(allowed, PushSender.IsPublic(IPAddress.Parse(address)));

    [Fact]
    public async Task APushIsEncryptedForItsBrowserAlone()
    {
        using ECDiffieHellman browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] point = Point(browser.ExportParameters(false).Q);
        byte[] auth = RandomNumberGenerator.GetBytes(16);
        byte[] body = [];
        string authorization = string.Empty;
        Mock<HttpMessageHandler> handler = new();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken cancellation) =>
            {
                body = await request.Content!.ReadAsByteArrayAsync(cancellation);
                authorization = request.Headers.GetValues("Authorization").Single();
                return new HttpResponseMessage(HttpStatusCode.Gone);
            });
        using PushSender sender = new(TimeProvider.System, handler.Object);
        string key = sender.CreateKey();

        bool gone = await sender.Send(
            new PushSubscription { Id = "1", Endpoint = "https://push.example.test/abc", P256dh = Base64Url.EncodeToString(point), Auth = Base64Url.EncodeToString(auth) },
            "hello"u8.ToArray(),
            key,
            "https://portal.test");

        Assert.True(gone);
        Assert.StartsWith("vapid t=", authorization);
        Assert.Contains($"k={sender.PublicKey(key)}", authorization);
        byte[] salt = body[..16];
        byte[] their = body[21..86];
        using ECDiffieHellman server = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = their[1..33], Y = their[33..] } });
        byte[] shared = browser.DeriveKeyFromHmac(server.PublicKey, HashAlgorithmName.SHA256, auth);
        byte[] material = HMACSHA256.HashData(shared, (byte[])[.. "WebPush: info\0"u8, .. point, .. their, 1]);
        byte[] prk = HMACSHA256.HashData(salt, material);
        byte[] contentKey = HMACSHA256.HashData(prk, (byte[])[.. "Content-Encoding: aes128gcm\0"u8, 1])[..16];
        byte[] nonce = HMACSHA256.HashData(prk, (byte[])[.. "Content-Encoding: nonce\0"u8, 1])[..12];
        byte[] plain = new byte[body.Length - 86 - 16];
        using AesGcm aes = new(contentKey, 16);
        aes.Decrypt(nonce, body.AsSpan(86, plain.Length), body.AsSpan(86 + plain.Length), plain);
        Assert.Equal("hello\u0002", Encoding.UTF8.GetString(plain));
    }

    private byte[] Point(ECPoint point)
        => [4, .. point.X!, .. point.Y!];
}
