namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>
/// An https server of one folder of repositories that only answers to its token: git's own smart protocol, and the
/// part of the Git LFS one that downloads. Git trusts its certificate while it runs.
/// </summary>
internal sealed class GitServer : IAsyncDisposable
{
    private readonly string root;

    private readonly string authorization;

    private readonly WebApplication app;

    private GitServer(string root, string token, X509Certificate2 certificate)
    {
        this.root = root;
        authorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"oauth2:{token}"));
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
        app = builder.Build();
        app.Run(Answer);
    }

    public string Url { get; private set; } = "";

    public static async Task<GitServer> Start(string root, string token)
    {
        using RSA key = RSA.Create(2048);
        CertificateRequest request = new("CN=127.0.0.1", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        SubjectAlternativeNameBuilder names = new();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using X509Certificate2 made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        GitServer server = new(root, token, X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), null));
        string trusted = Path.Combine(root, "server.pem");
        await File.WriteAllTextAsync(trusted, made.ExportCertificatePem());
        Environment.SetEnvironmentVariable("GIT_SSL_CAINFO", trusted);
        await server.app.StartAsync();
        server.Url = server.app.Urls.Single().TrimEnd('/');
        return server;
    }

    public async ValueTask DisposeAsync()
    {
        Environment.SetEnvironmentVariable("GIT_SSL_CAINFO", null);
        await app.DisposeAsync();
    }

    private async Task Answer(HttpContext context)
    {
        if (context.Request.Headers.Authorization.ToString() != authorization)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Basic realm=\"git\"";
            return;
        }

        string path = context.Request.Path.Value!;

        if (path.EndsWith("/info/lfs/objects/batch", StringComparison.Ordinal))
        {
            using JsonDocument asked = await JsonDocument.ParseAsync(context.Request.Body);
            object[] objects = [.. asked.RootElement.GetProperty("objects").EnumerateArray().Select(item => new
            {
                oid = item.GetProperty("oid").GetString(),
                size = item.GetProperty("size").GetInt64(),
                actions = new { download = new { href = $"{Url}/objects{path[..path.IndexOf("/info/", StringComparison.Ordinal)]}/{item.GetProperty("oid").GetString()}", header = new { Authorization = authorization } } }
            })];
            context.Response.ContentType = "application/vnd.git-lfs+json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { transfer = "basic", objects }));
        }
        else if (path.StartsWith("/objects/", StringComparison.Ordinal))
        {
            string[] parts = path["/objects/".Length..].Split('/');
            await context.Response.SendFileAsync(Path.Combine(root, parts[0], "lfs", "objects", parts[1][..2], parts[1][2..4], parts[1]));
        }
        else
        {
            await Backend(context, path);
        }
    }

    private async Task Backend(HttpContext context, string path)
    {
        ProcessStartInfo start = new("git", ["http-backend"]) { RedirectStandardInput = true, RedirectStandardOutput = true };
        start.Environment["GIT_PROJECT_ROOT"] = root;
        start.Environment["GIT_HTTP_EXPORT_ALL"] = "1";
        start.Environment["PATH_INFO"] = path;
        start.Environment["QUERY_STRING"] = context.Request.QueryString.Value!.TrimStart('?');
        start.Environment["REQUEST_METHOD"] = context.Request.Method;
        start.Environment["CONTENT_TYPE"] = context.Request.ContentType ?? "";
        start.Environment["HTTP_CONTENT_ENCODING"] = context.Request.Headers.ContentEncoding.ToString();
        start.Environment["GIT_PROTOCOL"] = context.Request.Headers["Git-Protocol"].ToString();
        using Process process = Process.Start(start)!;
        using MemoryStream body = new();
        await context.Request.Body.CopyToAsync(body);
        await process.StandardInput.BaseStream.WriteAsync(body.ToArray());
        process.StandardInput.Close();
        using MemoryStream answered = new();
        await process.StandardOutput.BaseStream.CopyToAsync(answered);
        await process.WaitForExitAsync();
        byte[] all = answered.ToArray();
        int split = all.AsSpan().IndexOf("\r\n\r\n"u8);

        foreach (string line in Encoding.ASCII.GetString(all, 0, split).Split("\r\n"))
        {
            string[] header = line.Split(": ", 2);

            if (header[0] == "Status")
            {
                context.Response.StatusCode = int.Parse(header[1].Split(' ')[0], CultureInfo.InvariantCulture);
            }
            else
            {
                context.Response.Headers[header[0]] = header[1];
            }
        }

        await context.Response.Body.WriteAsync(all.AsMemory(split + 4));
    }
}
