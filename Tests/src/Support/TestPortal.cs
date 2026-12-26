namespace Markwardt.Portal.Tests;

/// <summary>
/// A real portal running apps as child processes, with stand-ins for GitHub and the mail server.
/// </summary>
internal sealed class TestPortal : IAsyncDisposable
{
    private readonly TempFolder folder = new();

    private WebApplication app = null!;
    private Action<IServiceCollection> configure = null!;

    public FakeGitHub GitHub { get; } = new();

    public FakeSmtp Smtp { get; } = new();

    public PortalConfig Config { get; private set; } = null!;

    public IServiceProvider Services => app.Services;

    public string Url => Config.PortalUrl;

    public string Password { get; } = "correct horse battery";

    /// <summary>
    /// Gets what stands in for the executable of an installed portal: a script that runs this build, so that a portal
    /// that may update itself has one to download, keep and test-load modules with.
    /// </summary>
    public byte[] Executable { get; } = Encoding.UTF8.GetBytes($"#!/bin/sh\nexec dotnet \"{Path.Combine(AppContext.BaseDirectory, "Markwardt.Portal.dll")}\" \"$@\"\n");

    public static async Task<TestPortal> Start(TimeProvider? time = null, bool installed = false)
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
            GitHubApi = portal.GitHub.Url,
            StartTimeoutSeconds = 60,
        }.Resolve();

        // Nothing outside this machine knows these names, so asking whether they arrive is left out.
        Mock<IReachability> reachability = new();
        reachability.Setup(r => r.Reaches(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        portal.configure = services =>
        {
            services.AddSingleton(reachability.Object);
            services.AddSingleton(time ?? TimeProvider.System);
            services.AddLogging(logging => logging.ClearProviders());
            if (installed)
            {
                services.AddSingleton(portal.Install());
            }
        };
        await portal.Run();
        return portal;
    }

    /// <summary>Stops the portal and starts it again, as systemd does after <c>Restart</c>.</summary>
    public async Task Restart()
    {
        await app.StopAsync();
        await app.DisposeAsync();
        await Run();
    }

    /// <summary>Restarts the portal by way of its page, and waits for the apps to be started again.</summary>
    public async Task Restart(Browser admin)
    {
        TaskCompletionSource stopping = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = app.Lifetime.ApplicationStopping.Register(stopping.SetResult);
        (_, string body, _) = await admin.Submit($"{Url}/admin/system", "/admin/system/restart");
        Assert.True(body.Contains("Restarting..."), body);
        await stopping.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(Services.GetRequiredService<IRestart>().IsRequested);
        await Restart();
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
        Assert.True(status == HttpStatusCode.OK && body.Contains("Your modules"), $"Signing in failed ({status}):\n{body}");
        return browser;
    }

    /// <summary>Publishes a release of the sample module.</summary>
    public async Task Release(string tag)
        => GitHub.Publish("owner/sample", tag, await Published.Sample());

    private PortalInstallation Install()
    {
        string executable = folder.File("Markwardt.Portal");
        if (!File.Exists(executable))
        {
            File.WriteAllBytes(executable, Executable);
            File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return PortalInstallation.Current() with { Executable = executable };
    }

    private async Task Run()
    {
        app = await PortalServer.Build(Config, configure);
        await app.StartAsync();
        await Services.GetRequiredService<IAppManager>().Ready.WaitAsync(TimeSpan.FromSeconds(60));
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
