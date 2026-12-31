namespace Markwardt.Portal.Tests;

/// <summary>
/// What stands in front of a portal that visitors reach over HTTPS: it ends the encryption and passes everything on.
/// One other subdomain is not the portal's and answers with an empty page of its own, as another program there would.
/// </summary>
internal sealed class TlsFront : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopping = new();
    private readonly ConcurrentDictionary<Task, bool> serving = new();
    private readonly X509Certificate2 certificate;
    private readonly Task accepting;

    public TlsFront()
    {
        certificate = Certificate();
        listener.Start();
        accepting = Accept();
    }

    /// <summary>Gets the subdomain that is served by something else than the portal.</summary>
    public static string Foreign { get; } = "other.portal.test";

    /// <summary>Gets the port listened on.</summary>
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>Gets or sets the port of the portal that requests are passed on to.</summary>
    public int Target { get; set; }

    /// <summary>Gets what a browser is given to trust the certificate by: the hash of its public key.</summary>
    public string Fingerprint => Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        listener.Stop();
        await accepting;
        await Task.WhenAll(serving.Keys).WaitAsync(TimeSpan.FromSeconds(10));
        certificate.Dispose();
        stopping.Dispose();
    }

    private X509Certificate2 Certificate()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=portal.test", key, HashAlgorithmName.SHA256);
        SubjectAlternativeNameBuilder names = new();
        names.AddDnsName("portal.test");
        names.AddDnsName("*.portal.test");
        request.CertificateExtensions.Add(names.Build());
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private async Task Accept()
    {
        try
        {
            while (true)
            {
                Task served = Serve(await listener.AcceptTcpClientAsync(stopping.Token));
                serving[served] = true;
                _ = served.ContinueWith(done => serving.TryRemove(done, out _), TaskScheduler.Default);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task Serve(TcpClient client)
    {
        using TcpClient owned = client;
        try
        {
            await using SslStream secure = new(client.GetStream());
            await secure.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, stopping.Token);
            if (secure.TargetHostName == Foreign)
            {
                await Answer(secure);
                return;
            }

            using TcpClient portal = new();
            await portal.ConnectAsync(IPAddress.Loopback, Target, stopping.Token);
            await using NetworkStream plain = portal.GetStream();
            using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
            Task[] copying = [secure.CopyToAsync(plain, either.Token), plain.CopyToAsync(secure, either.Token)];
            await Task.WhenAny(copying);
            await either.CancelAsync();
            await Task.WhenAll(copying);
        }
        catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException or OperationCanceledException)
        {
            // Browsers drop connections as they please.
        }
    }

    private async Task Answer(SslStream secure)
    {
        using StreamReader reader = new(secure, Encoding.ASCII, leaveOpen: true);
        while (await reader.ReadLineAsync(stopping.Token) is { Length: > 0 })
        {
        }

        string page = "<!DOCTYPE html><title>Another Site</title><p>Another program's page.</p>";
        await secure.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {page.Length}\r\nConnection: close\r\n\r\n{page}"), stopping.Token);
        await secure.FlushAsync(stopping.Token);
    }
}
