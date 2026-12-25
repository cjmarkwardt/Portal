namespace Markwardt.Portal.Tests;

/// <summary>
/// A real portal running apps as child processes, with stand-ins for GitHub and the mail server.
/// </summary>
internal sealed class TestPortal : IAsyncDisposable
{
    private readonly TempFolder folder = new();

    private WebApplication app = null!;

    public FakeGitHub GitHub { get; } = new();

    public FakeSmtp Smtp { get; } = new();

    public PortalConfig Config { get; private set; } = null!;

    public IServiceProvider Services => app.Services;

    public string Url => Config.PortalUrl;

    public string Password { get; } = "correct horse battery";

    public static async Task<TestPortal> Start(TimeProvider? time = null)
    {
        TestPortal portal = new();
        await portal.GitHub.Start();
        int port;
        int localPort;
        using (TcpListener probe = new(IPAddress.Loopback, 0))
        using (TcpListener localProbe = new(IPAddress.Loopback, 0))
        {
            probe.Start();
            localProbe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            localPort = ((IPEndPoint)localProbe.LocalEndpoint).Port;
        }

        portal.Config = new PortalConfig
        {
            Domain = "portal.test",
            Scheme = "http",
            Port = port,
            PublicPort = port,
            LocalPort = localPort,
            DataFolder = portal.folder.File("data"),
            RuntimeFolder = portal.folder.File("run"),
            Runner = "process",
            GitHubApi = portal.GitHub.Url,
            StartTimeoutSeconds = 60,
        }.Resolve();

        // Nothing outside this machine knows these names, so asking whether they arrive is left out.
        Mock<IReachability> reachability = new();
        reachability.Setup(r => r.Reaches(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        portal.app = await PortalServer.Build(portal.Config, services =>
        {
            services.AddSingleton(reachability.Object);
            services.AddSingleton(time ?? TimeProvider.System);
            services.AddLogging(logging => logging.ClearProviders());
        });
        await portal.app.StartAsync();
        return portal;
    }

    public Browser Browser()
        => new(Config.Port);

    /// <summary>A browser on this computer, at local administration.</summary>
    public Browser Local()
        => new(Config.LocalPort);

    public string AppUrl(string subdomain)
        => Config.Url(subdomain);

    /// <summary>Creates an administrator and returns a browser signed in as them.</summary>
    public async Task<Browser> Admin(string email = "admin@example.test")
    {
        await Services.GetRequiredService<IAccountService>().MakeAdmin(email, Password);
        return await SignedIn(email);
    }

    public async Task<Browser> SignedIn(string email, string? password = null)
    {
        Browser browser = Browser();
        (HttpStatusCode status, string body, _) = await browser.Submit($"{Url}/login", "/login", ("email", email), ("password", password ?? Password));
        Assert.True(status == HttpStatusCode.OK && body.Contains("Your apps"), $"Signing in failed ({status}):\n{body}");
        return browser;
    }

    /// <summary>Publishes a release of the sample app.</summary>
    public async Task Release(string tag, Action<Dictionary<string, byte[]>>? change = null)
    {
        Dictionary<string, byte[]> files = await SamplePackage.Files();
        change?.Invoke(files);
        GitHub.Publish("owner/sample", tag, Make.Zip(files));
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
        await GitHub.DisposeAsync();
        Smtp.Dispose();
        folder.Dispose();
    }
}
