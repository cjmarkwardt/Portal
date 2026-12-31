namespace Markwardt.Portal;

/// <summary>
/// Puts the portal together: its services, what it listens on, and how a request finds its way.
/// </summary>
internal static class PortalServer
{
    /// <summary>Builds the portal, which the caller then starts.</summary>
    public static async Task<WebApplication> Build(PortalConfig config, Action<IServiceCollection>? configure = null, IModuleCatalog? modules = null, CancellationToken cancellation = default)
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
        services.AddAccounts();
        services.AddSingleton<IMailStore, MailStore>();
        services.AddSingleton<IMailTransport, MailTransport>();
        services.AddSingleton<IMailService, MailService>();
        services.AddSingleton<IReleaseSource, ReleaseSource>();
        services.AddSingleton<IAppStore, AppStore>();
        services.AddSingleton<ICommandRunner, CommandRunner>();
        IModuleCatalog catalog = modules ?? ModuleCatalog.BuiltIn();
        services.AddSingleton(catalog);
        services.AddSingleton<IModuleFiles, ModuleFiles>();
        services.AddSingleton<IModuleStates, ModuleStates>();
        services.AddSingleton<IModuleLogs, ModuleLogs>();
        services.AddSingleton<IDrives, Drives>();
        services.AddSingleton<IFolderAccess, FolderAccess>();
        services.AddSingleton<IFileTree, FileTree>();
        services.AddSingleton<ISpaces, Spaces>();
        services.AddSingleton<ISpaceMover, SpaceMover>();
        services.AddSingleton<IStorageGate, StorageGate>();
        services.AddSingleton<IMaintenance, Maintenance>();
        services.AddSingleton<IMaintenanceControl, MaintenanceControl>();
        services.AddSingleton<IPortalBackups, PortalBackups>();
        services.AddSingleton<IEndpointGroup, StorageAdminApi>();
        services.AddSingleton<IModulePortals, ModulePortals>();

        // Under systemd a worker is a service of its own; anywhere else it is a process of the portal.
        if (System.Environment.GetEnvironmentVariable(Installer.SupervisedVariable) == "1")
        {
            services.AddSingleton<IWorkerHost, SystemdWorkerHost>();
        }
        else
        {
            services.AddSingleton<IWorkerHost, ProcessWorkerHost>();
        }

        services.AddSingleton<IMessagePolicy, MessagePolicy>();
        services.AddSingleton<IMessageService, MessageService>();
        services.AddSingleton<IUploadService, UploadService>();
        services.AddSingleton<IPartUploads>(provider => new IPartUploads.Factory().Create(provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IPushSender, PushSender>();
        services.AddSingleton<IPushService, PushService>();
        services.AddSingleton<IScreens, Screens>();
        services.AddSingleton<INotices, Notices>();
        services.AddSingleton<IAdminNotices, AdminNotices>();
        services.AddSingleton<IDataExport, DataExport>();
        services.AddSingleton<ILegalPages, LegalPages>();
        services.AddSingleton<IModuleHost, ModuleHost>();
        services.AddSingleton<IAccountHooks>(provider => provider.GetRequiredService<IModuleHost>());
        services.AddSingleton<IReservedApi, ReservedApi>();
        services.AddSingleton<IAppManager, AppManager>();
        services.AddSingleton<IRestart, Restart>();
        services.AddSingleton<IPortalUpdater, PortalUpdater>();
        services.AddSingleton<IReachability, Reachability>();
        services.AddSingleton<IConnectionRegistry, ConnectionRegistry>();
        services.AddSingleton<IPortalCookies, PortalCookies>();
        services.AddSingleton<IClientFiles, ClientFiles>();
        services.AddSingleton<IPortalSite, PortalSite>();
        services.AddSingleton<IEndpointGroup, MeApi>();
        services.AddSingleton<IEndpointGroup, SessionApi>();
        services.AddSingleton<IEndpointGroup, AccountApi>();
        services.AddSingleton<IEndpointGroup, ModuleAdminApi>();
        services.AddSingleton<IEndpointGroup, UserAdminApi>();
        services.AddSingleton<IEndpointGroup, MailAdminApi>();
        services.AddSingleton<IEndpointGroup, SystemAdminApi>();
        services.AddSingleton<IEndpointGroup, MessageApi>();
        services.AddSingleton<IEndpointGroup, NoticeApi>();
        services.AddSingleton<IEndpointGroup, MessageAdminApi>();
        services.AddSingleton<IEndpointGroup, LegalApi>();
        services.AddHostedService<MailDelivery>();
        services.AddHostedService<PeriodicTasks>();
        services.AddHostedService<PushDelivery>();

        // Every module is in the container whether it is enabled or not, and each sees the portal as its own.
        services.AddPortalPermissions();
        services.AddSingleton<MatcherPolicy, ModuleMatcherPolicy>();
        foreach (BuiltInModule module in catalog.Modules)
        {
            services.AddKeyedSingleton(module.Id, (provider, key) => provider.GetRequiredService<IModulePortals>().Create((string)key!));
            module.Instance.Add(services);
        }

        configure?.Invoke(services);

        // After the above, which may clear where the portal logs to: a module's log is part of the portal.
        services.AddSingleton<ILoggerProvider>(provider => provider.GetRequiredService<IModuleLogs>());

        WebApplication app = builder.Build();
        await app.Services.GetRequiredService<IDatabase>().Initialize(cancellation);
        await app.Services.GetRequiredService<IAddressHasher>().Load(cancellation);
        await app.Services.GetRequiredService<IMaintenance>().Load(cancellation);
        await app.Services.GetRequiredService<ISpaces>().Load(cancellation);
        await app.Services.GetRequiredService<IAccountUpgrade>().Prepare(cancellation);
        Route(app, config);
        app.Lifetime.ApplicationStopping.Register(app.Services.GetRequiredService<IModuleHost>().Stopping);
        return app;
    }

    private static void Route(WebApplication app, PortalConfig config)
    {
        PortalInstance instance = app.Services.GetRequiredService<PortalInstance>();
        PortalInstallation installation = app.Services.GetRequiredService<PortalInstallation>();
        IPortalSite site = app.Services.GetRequiredService<IPortalSite>();
        IClientFiles files = app.Services.GetRequiredService<IClientFiles>();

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
                await context.Response.WriteAsJsonAsync(new { instance = instance.Id, version = installation.Version });
                return;
            }

            await next(context);
        });
        app.Use(site.Invoke);
        app.UseWebSockets();

        FileExtensionContentTypeProvider types = new();
        types.Mappings[".wasm"] = "application/wasm";
        types.Mappings[".dat"] = "application/octet-stream";
        types.Mappings[".blat"] = "application/octet-stream";
        types.Mappings[".webmanifest"] = "application/manifest+json";
        StaticFileOptions options = new()
        {
            FileProvider = files,
            ContentTypeProvider = types,
            ServeUnknownFileTypes = true,
            DefaultContentType = "application/octet-stream",

            // "private" keeps a proxy from replacing this: Cloudflare otherwise lets browsers keep scripts for hours.
            OnPrepareResponse = served => served.Context.Response.Headers.CacheControl = "private, no-cache",
        };

        // Only the web app's own files, which hold nothing secret, so compressing them over HTTPS gives nothing away.
        app.UseWhen(
            context => context.Request.Path.Value is { } path && (path.StartsWith("/_framework/", StringComparison.Ordinal) || path.StartsWith("/_content/", StringComparison.Ordinal)),
            branch => branch.UseResponseCompression());
        app.UseStaticFiles(options);
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();

        // The fallback below leaves out addresses that look like file names; a page opened at one, such as a version
        // number, is still the web app's.
        app.Use((context, next) =>
        {
            if (context.GetEndpoint() is null && HttpMethods.IsGet(context.Request.Method) && Path.HasExtension(context.Request.Path.Value)
                && context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
            {
                context.Request.Path = "/index.html";
            }

            return next(context);
        });
        app.UseStaticFiles(options);

        foreach (IEndpointGroup group in app.Services.GetServices<IEndpointGroup>())
        {
            group.Map(app);
        }

        foreach (BuiltInModule module in app.Services.GetRequiredService<IModuleCatalog>().Modules)
        {
            module.Instance.Map(app.MapGroup(string.Empty).WithMetadata(new ModuleEndpoint(module.Id)));
        }

        IReservedApi reserved = app.Services.GetRequiredService<IReservedApi>();
        app.Map($"{PortalProtocol.ReservedPath}/{{**rest}}", (RequestDelegate)(async context =>
        {
            Viewer? viewer = Viewer.Of(context);
            PortalCaller caller = new()
            {
                User = viewer?.User,
                Access = viewer?.Access ?? new Access(),
                IsLocal = context.Connection.LocalPort == config.LocalPort,
            };
            context.Request.Path.StartsWithSegments(PortalProtocol.ReservedPath, out PathString rest);
            if (!await reserved.Handle(context, rest, caller))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
            }
        }));
        app.MapFallbackToFile("index.html", options);
    }
}
