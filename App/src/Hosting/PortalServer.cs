namespace Markwardt.Portal;

/// <summary>
/// Puts the portal together: its services, what it listens on, and how a request finds its way.
/// </summary>
internal static class PortalServer
{
    /// <summary>Builds the portal, which the caller then starts.</summary>
    public static async Task<WebApplication> Build(PortalConfig config, Action<IServiceCollection>? configure = null, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(config.DataFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Directory.CreateDirectory(config.RuntimeFolder!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        AppFolders folders = new(config);
        File.Delete(folders.ApiSocket);

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, EnvironmentName = Environments.Production });
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning).AddFilter("Yarp", LogLevel.Warning).AddFilter("System.Net.Http", LogLevel.Warning);
        builder.Host.UseSystemd();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;

            // Loopback only: the outside world arrives through whatever is in front, such as a tunnel.
            options.ListenLocalhost(config.Port);
            options.ListenLocalhost(config.LocalPort);
            options.ListenUnixSocket(folders.ApiSocket, listen => listen.Use(next => connection =>
            {
                connection.Features.Set(new ApiConnection());
                return next(connection);
            }));
        });

        IServiceCollection services = builder.Services;
        services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5));
        services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(config.DataFolder, "keys"))).SetApplicationName("portal");
        // Linux has nothing to lock the keys to the account with. Saying they are stored plain on purpose stops the warning about it.
        services.Configure<KeyManagementOptions>(options => options.XmlEncryptor = new NullXmlEncryptor());
        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = config.IsSecure ? "__Host-portal_csrf" : "portal_csrf";
            options.Cookie.SecurePolicy = config.IsSecure ? CookieSecurePolicy.Always : CookieSecurePolicy.None;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.Path = "/";
            options.SuppressXFrameOptionsHeader = false;
        });
        services.AddHttpForwarder();
        services.AddSingleton(config);
        services.AddSingleton<IAppFolders>(folders);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(PortalInstallation.Current());
        services.AddSingleton<PortalInstance>();
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromMinutes(10) });
        services.AddSingleton<IDatabase>(new Database(Path.Combine(config.DataFolder, "portal.db")));
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<IUserStore, UserStore>();
        services.AddSingleton<IRoleStore, RoleStore>();
        services.AddSingleton<ISessionStore, SessionStore>();
        services.AddSingleton<ITokenStore, TokenStore>();
        services.AddSingleton<IPasswords, Passwords>();
        services.AddSingleton<ILoginThrottle, LoginThrottle>();
        services.AddSingleton<IAccessService, AccessService>();
        services.AddSingleton<IAccountService, AccountService>();
        services.AddSingleton<IMailStore, MailStore>();
        services.AddSingleton<IMailTransport, MailTransport>();
        services.AddSingleton<IMailService, MailService>();
        services.AddSingleton<IReleaseSource, ReleaseSource>();
        services.AddSingleton<IAppStore, AppStore>();
        services.AddSingleton<ICommandRunner, CommandRunner>();
        services.AddSingleton<IAppPackage, AppPackage>();
        if (config.Runner == "systemd")
        {
            services.AddSingleton<IAppRunner, SystemdRunner>();
        }
        else
        {
            services.AddSingleton<IAppRunner, ProcessRunner>();
        }

        services.AddSingleton<IAppClients, AppClients>();
        services.AddSingleton<IHealthProbe, HealthProbe>();
        services.AddSingleton<IAppManager, AppManager>();
        services.AddSingleton<IPortalUpdater, PortalUpdater>();
        services.AddSingleton<IReachability, Reachability>();
        services.AddSingleton<IConnectionRegistry, ConnectionRegistry>();
        services.AddSingleton<IAuthorizationCodes, AuthorizationCodes>();
        services.AddSingleton<IPortalCookies, PortalCookies>();
        services.AddSingleton<IAppGateway, AppGateway>();
        services.AddSingleton<IFlash, Flash>();
        services.AddSingleton<IPortalSite, PortalSite>();
        services.AddSingleton<IAppApi, AppApi>();
        services.AddSingleton<IPages, AuthPages>();
        services.AddSingleton<IPages, UserPages>();
        services.AddSingleton<IPages, AdminAppPages>();
        services.AddSingleton<IPages, AdminUserPages>();
        services.AddSingleton<IPages, AdminRolePages>();
        services.AddSingleton<IPages, AdminMailPages>();
        services.AddSingleton<IPages, AdminSystemPages>();
        services.AddHostedService<MailDelivery>();
        services.AddHostedService<PeriodicTasks>();
        configure?.Invoke(services);

        WebApplication app = builder.Build();
        await app.Services.GetRequiredService<IDatabase>().Initialize(cancellation);
        Route(app, config);
        return app;
    }

    private static void Route(WebApplication app, PortalConfig config)
    {
        PortalInstance instance = app.Services.GetRequiredService<PortalInstance>();
        IPortalSite site = app.Services.GetRequiredService<IPortalSite>();
        IAppStore apps = app.Services.GetRequiredService<IAppStore>();
        IAppGateway gateway = app.Services.GetRequiredService<IAppGateway>();

        app.Use(async (context, next) =>
        {
            if (context.Features.Get<ApiConnection>() is not null)
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    await next(context);
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            // What is in front speaks to the portal in plain HTTP; visitors see the configured scheme and arrive from the named address.
            // The local port has nothing in front of it.
            bool local = context.Connection.LocalPort == config.LocalPort;
            if (!local)
            {
                context.Request.Scheme = config.Scheme;
            }

            if (!local
                && config.ClientIpHeader is { Length: > 0 } header
                && context.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote)
                && IPAddress.TryParse(context.Request.Headers[header].ToString(), out IPAddress? client))
            {
                context.Connection.RemoteIpAddress = client;
            }

            if (context.Request.Path == Reachability.PingPath)
            {
                await context.Response.WriteAsJsonAsync(new { instance = instance.Id });
                return;
            }

            // Only the portal is on the local port, never an app.
            if (local)
            {
                await site.Invoke(context, next);
                return;
            }

            string host = context.Request.Host.Host.TrimEnd('.').ToLowerInvariant();
            if (host == config.PortalHost)
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await site.Invoke(context, next);
                return;
            }

            if (host.EndsWith($".{config.Domain}", StringComparison.Ordinal)
                && await apps.FindBySubdomain(host[..^(config.Domain.Length + 1)], context.RequestAborted) is { } found)
            {
                await gateway.Handle(context, found);
                return;
            }

            await Page.Message(context, StatusCodes.Status404NotFound, "Nothing here", "There is no app at this address.", ($"{config.PortalUrl}/", "Go to the portal"));
        });

        foreach (IPages pages in app.Services.GetServices<IPages>())
        {
            pages.Map(app);
        }

        app.Services.GetRequiredService<IAppApi>().Map(app);
    }
}
