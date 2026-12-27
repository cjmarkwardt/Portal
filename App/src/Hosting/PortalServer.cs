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

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, EnvironmentName = Environments.Production });
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning).AddFilter("System.Net.Http", LogLevel.Warning);
        builder.Host.UseSystemd();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;

            // Sockets that systemd holds stay open while the portal restarts, so that requests wait rather than fail.
            if (System.Environment.GetEnvironmentVariable("LISTEN_PID") == System.Environment.ProcessId.ToString(CultureInfo.InvariantCulture))
            {
                options.UseSystemd();
            }
            else
            {
                // Loopback only: the outside world arrives through whatever is in front, such as a tunnel.
                options.ListenLocalhost(config.Port);
                options.ListenLocalhost(config.LocalPort);
            }
        });

        IServiceCollection services = builder.Services;
        services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5));
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = [.. ResponseCompressionDefaults.MimeTypes, "application/wasm", "application/octet-stream"];
        });
        services.AddSingleton(config);
        services.AddSingleton<IAppFolders, AppFolders>();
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
        services.AddSingleton<IAccountGate, AccountGate>();
        services.AddSingleton<IEmailChangeStore, EmailChangeStore>();
        services.AddSingleton<IInviteStore, InviteStore>();
        services.AddSingleton<IAccountService, AccountService>();
        services.AddSingleton<IInviteService, InviteService>();
        services.AddSingleton<IJoinService, JoinService>();
        services.AddSingleton<IMailStore, MailStore>();
        services.AddSingleton<IMailTransport, MailTransport>();
        services.AddSingleton<IMailService, MailService>();
        services.AddSingleton<IReleaseSource, ReleaseSource>();
        services.AddSingleton<IAppStore, AppStore>();
        services.AddSingleton<IBundle, Bundle>();
        services.AddSingleton<ICommandRunner, CommandRunner>();
        services.AddSingleton<IModuleFile, ModuleFile>();
        services.AddSingleton<IModulePackage, ModulePackage>();
        services.AddSingleton<IModuleLoader, ModuleLoader>();
        services.AddSingleton<IModuleRequests, ModuleRequests>();
        services.AddSingleton<IModulePortals, ModulePortals>();
        services.AddSingleton<ICrashLog, CrashLog>();

        // Under systemd a worker is a service of its own; anywhere else it is a process of the portal.
        if (System.Environment.GetEnvironmentVariable(Installer.SupervisedVariable) == "1")
        {
            services.AddSingleton<IWorkerHost, SystemdWorkerHost>();
        }
        else
        {
            services.AddSingleton<IWorkerHost, ProcessWorkerHost>();
        }

        services.AddSingleton<IModuleHost, ModuleHost>();
        services.AddSingleton<IModuleCheck, ModuleCheck>();
        services.AddSingleton<IAppManager, AppManager>();
        services.AddSingleton<IRestart, Restart>();
        services.AddSingleton<IPortalUpdater, PortalUpdater>();
        services.AddSingleton<IReachability, Reachability>();
        services.AddSingleton<IConnectionRegistry, ConnectionRegistry>();
        services.AddSingleton<IAuthorizationCodes, AuthorizationCodes>();
        services.AddSingleton<IPortalCookies, PortalCookies>();
        services.AddSingleton<IAppGateway, AppGateway>();
        services.AddSingleton<IWaitingUpdates, WaitingUpdates>();
        services.AddSingleton<IClientFiles, ClientFiles>();
        services.AddSingleton<IPortalSite, PortalSite>();
        services.AddSingleton<IEndpointGroup, AuthorizeEndpoint>();
        services.AddSingleton<IEndpointGroup, MeApi>();
        services.AddSingleton<IEndpointGroup, SessionApi>();
        services.AddSingleton<IEndpointGroup, AccountApi>();
        services.AddSingleton<IEndpointGroup, ModuleAdminApi>();
        services.AddSingleton<IEndpointGroup, UserAdminApi>();
        services.AddSingleton<IEndpointGroup, RoleAdminApi>();
        services.AddSingleton<IEndpointGroup, MailAdminApi>();
        services.AddSingleton<IEndpointGroup, SystemAdminApi>();
        services.AddHostedService<MailDelivery>();
        services.AddHostedService<PeriodicTasks>();
        configure?.Invoke(services);

        WebApplication app = builder.Build();
        await app.Services.GetRequiredService<IDatabase>().Initialize(cancellation);
        Route(app, config);
        app.Lifetime.ApplicationStopping.Register(app.Services.GetRequiredService<IModuleHost>().Stopping);
        return app;
    }

    private static void Route(WebApplication app, PortalConfig config)
    {
        PortalInstance instance = app.Services.GetRequiredService<PortalInstance>();
        IPortalSite site = app.Services.GetRequiredService<IPortalSite>();
        IAppStore apps = app.Services.GetRequiredService<IAppStore>();
        IAppGateway gateway = app.Services.GetRequiredService<IAppGateway>();

        IAppManager manager = app.Services.GetRequiredService<IAppManager>();

        app.Use(async (context, next) =>
        {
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
                await site.Invoke(context, next);
                return;
            }

            if (host.EndsWith($".{config.Domain}", StringComparison.Ordinal))
            {
                // While the portal is still starting the apps, requests for them wait, as they do while it is restarting.
                await manager.Ready.WaitAsync(context.RequestAborted);
                if (await apps.FindBySubdomain(host[..^(config.Domain.Length + 1)], context.RequestAborted) is { } found)
                {
                    await gateway.Handle(context, found);
                    return;
                }
            }

            await Page.Message(context, StatusCodes.Status404NotFound, "Nothing here", "There is no module at this address.", ($"{config.PortalUrl}/", "Go to the portal"));
        });

        foreach (IEndpointGroup group in app.Services.GetServices<IEndpointGroup>())
        {
            group.Map(app);
        }

        // An address of the API that does not exist is not a page of the web app.
        app.Map("/api/{**rest}", () => Results.NotFound());
        app.MapPortalClient(app.Services.GetRequiredService<IClientFiles>());
    }
}
