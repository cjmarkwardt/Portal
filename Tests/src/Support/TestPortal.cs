namespace Markwardt.Portal.Tests;

/// <summary>
/// A real portal with the modules a test gives it, and stand-ins for GitHub and the mail server.
/// </summary>
internal sealed class TestPortal : IAsyncDisposable
{
    private readonly TempFolder folder = new();

    private WebApplication app = null!;
    private Action<IServiceCollection> configure = null!;

    private IModuleCatalog modules = null!;
    private int? secure;

    public FakeGitHub GitHub { get; } = new();

    public FakeSmtp Smtp { get; } = new();

    public PortalConfig Config { get; private set; } = null!;

    /// <summary>Gets what says which addresses arrive at the portal, which all do unless a test says otherwise.</summary>
    public Mock<IReachability> Reachability { get; private set; } = null!;

    public IServiceProvider Services => app.Services;

    public string Url => Config.PortalUrl;

    public string Password { get; } = "correct horse battery";

    /// <summary>Gets what stands in for the executable of an installed portal, for one that may update itself.</summary>
    public byte[] Executable { get; } = Encoding.UTF8.GetBytes("#!/bin/sh\n");

    public static async Task<TestPortal> Start(TimeProvider? time = null, bool installed = false, IModuleCatalog? modules = null, Func<PortalConfig, Task>? seed = null, Action<IServiceCollection>? also = null, int? securePort = null)
    {
        TestPortal portal = new() { secure = securePort };
        await portal.GitHub.Start();
        // Nothing outside this machine knows these names, so asking whether they arrive is left out.
        Mock<IReachability> reachability = new();
        reachability.Setup(r => r.Reaches(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        portal.Choose();
        if (seed is not null)
        {
            await seed(portal.Config);
        }

        portal.Reachability = reachability;
        portal.modules = modules ?? new ModuleCatalog([]);
        portal.configure = services =>
        {
            services.AddSingleton(reachability.Object);
            // The portal finds its own names on this machine too.
            services.AddSingleton(new HttpClient(Handler(portal.Config.Port)) { Timeout = TimeSpan.FromMinutes(10) });

            // Never systemd's, even when the tests run below a portal that is.
            services.AddSingleton<IWorkerHost, ProcessWorkerHost>();
            services.AddSingleton(time ?? TimeProvider.System);
            services.AddLogging(logging => logging.ClearProviders());
            also?.Invoke(services);
            if (installed)
            {
                services.AddSingleton(portal.Install());
            }
        };

        // Another test can take a port between its being found free and the portal listening on it.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await portal.Run();
                return portal;
            }
            catch (IOException) when (attempt < 5)
            {
                await portal.app.DisposeAsync();
                portal.Choose();
            }
        }
    }

    /// <summary>Stops the portal and starts it again, as systemd does after <c>Restart</c>, doing something in between.</summary>
    public async Task Restart(Func<Task>? meanwhile = null)
    {
        await app.StopAsync();
        await app.DisposeAsync();
        if (meanwhile is not null)
        {
            await meanwhile();
        }

        await Run();
    }

    /// <summary>Restarts the portal by way of its page, and waits for the apps to be started again.</summary>
    public async Task Restart(Browser admin)
    {
        TaskCompletionSource stopping = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = app.Lifetime.ApplicationStopping.Register(stopping.SetResult);
        (HttpStatusCode status, string body) = await admin.Call($"{Url}/_portal/admin/system/restart", new { });
        Assert.True(status == HttpStatusCode.OK && body.Contains("\"instance\":\""), body);
        await stopping.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(Services.GetRequiredService<IRestart>().IsRequested);
        await Restart();
    }

    /// <summary>Waits for the portal to end by itself, as it does when it cannot start.</summary>
    public async Task Stopped()
    {
        TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = app.Lifetime.ApplicationStopped.Register(stopped.SetResult);
        app.Lifetime.ApplicationStopping.Register(() => _ = app.StopAsync());
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(30));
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

    /// <summary>Makes an account that can sign in, holding the roles given, and returns its identifier.</summary>
    public async Task<string> Account(string email, string? name = null, params HeldRole[] roles)
    {
        string id = Guid.NewGuid().ToString("N");
        await Services.GetRequiredService<IUserStore>().Add(new User { Id = id, Email = email, Name = name ?? email.Split('@')[0], PasswordHash = Services.GetRequiredService<IPasswords>().Hash(Password) });
        if (roles.Length > 0)
        {
            await Services.GetRequiredService<IRoleStore>().Set(id, roles, [.. roles.Select(role => role.Module)]);
        }

        return id;
    }

    public async Task<Browser> SignedIn(string email, string? password = null)
    {
        Browser browser = Browser();
        await browser.Do($"{Url}/_portal/session", new SignInRequest { Email = email, Password = password ?? Password });
        Assert.True((await browser.Read<MeView>($"{Url}/_portal/viewer")).SignedIn);
        return browser;
    }

    /// <summary>Points the portal's mail at the stand-in server.</summary>
    public async Task SetUpMail()
        => await Services.GetRequiredService<IMailService>().SaveSettings(new MailSettings
        {
            Host = "127.0.0.1",
            Port = Smtp.Port,
            Security = "none",
            User = string.Empty,
            FromAddress = "portal@example.test",
        });

    private void Choose()
    {
        using TcpListener probe = new(IPAddress.Loopback, 0);
        using TcpListener localProbe = new(IPAddress.Loopback, 0);
        probe.Start();
        localProbe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        Config = new PortalConfig
        {
            Domain = "portal.test",

            // Reached over HTTPS, it goes by the names a real one does.
            PortalSubdomain = secure is null ? "portal" : "www",
            Scheme = secure is null ? "http" : "https",
            Port = port,
            PublicPort = secure ?? port,
            LocalPort = ((IPEndPoint)localProbe.LocalEndpoint).Port,
            DataFolder = folder.File("data"),
            GitHubApi = GitHub.Url,
            StartTimeoutSeconds = 60,
        }.Resolve();
    }

    private static SocketsHttpHandler Handler(int port)
        => new()
        {
            ConnectCallback = async (context, cancellation) =>
            {
                Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                if (context.DnsEndPoint.Host.EndsWith("portal.test", StringComparison.Ordinal))
                {
                    await socket.ConnectAsync(IPAddress.Loopback, port, cancellation);
                }
                else
                {
                    await socket.ConnectAsync(context.DnsEndPoint, cancellation);
                }

                return new NetworkStream(socket, ownsSocket: true);
            },
        };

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
        app = await PortalServer.Build(Config, configure, modules);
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
