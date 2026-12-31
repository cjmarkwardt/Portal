namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Puts the worker together: an HTTP server on a Unix socket that answers the requests of the protocol.
/// </summary>
internal static class WorkerHost
{
    /// <summary>Builds the worker.</summary>
    /// <param name="options">How it was started.</param>
    /// <returns>The application, not yet running.</returns>
    public static WebApplication Build(WorkerOptions options)
    {
        Directory.CreateDirectory(options.Data);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options.Socket))!);
        File.Delete(options.Socket);
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = options.Data });
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.ListenUnixSocket(options.Socket));
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        IServiceCollection services = builder.Services;
        services.AddSingleton(options);
        services.AddSingleton<IDataFiles, DataFiles>();
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<IMachine, HostMachine>();
        services.AddSingleton<IGit, Git>();
        services.AddSingleton<ILfs, Lfs>();
        services.AddSingleton<IRepositoryStore, RepositoryStore>();
        services.AddSingleton<ICopyStore, CopyStore>();
        services.AddSingleton<ITreeWriter, TreeWriter>();
        services.AddSingleton<IChangeBranches, ChangeBranches>();
        services.AddSingleton<ITreeReader, TreeReader>();
        services.AddSingleton<IActionsReader, ActionsReader>();
        services.AddSingleton<IBackupStore, BackupStore>();
        services.AddSingleton<IImporter, Importer>();
        services.AddSingleton<IPublicNetwork, PublicNetwork>();
        services.AddSingleton<IGuardedProxy.IFactory, IGuardedProxy.Factory>();
        services.AddSingleton<ILfsDownloader>(provider => new LfsDownloader(() => new SocketsHttpHandler
        {
            // A proxy of the computer's settings would connect wherever it is asked to.
            UseProxy = false,
            ConnectCallback = async (context, cancellation) => new NetworkStream(await provider.GetRequiredService<IPublicNetwork>().Connect(context.DnsEndPoint.Host, context.DnsEndPoint.Port, cancellation), true)
        }));
        services.AddSingleton<ISourceStore, SourceStore>();
        services.AddSingleton<IGitServer, GitServer>();
        services.AddSingleton<ISetupSources, SetupSources>();
        services.AddSingleton<ITidier, Tidier>();
        services.AddSingleton<IOpenSuites, OpenSuites>();

        services.AddSingleton<ISuiteDisk, SuiteDisk>();
        services.AddSingleton<IHostTools, HostTools>();

        if (options.IsDirect)
        {
            services.AddSingleton<ISandbox, DirectSandbox>();
            services.AddSingleton<IIsolation, NoIsolation>();
        }
        else if (!options.IsRunner)
        {
            services.AddSingleton<ISandbox, PlainSandbox>();
            services.AddSingleton<IIsolation, NoIsolation>();
        }
        else
        {
            services.AddSingleton<IIncus, Incus>();
            services.AddSingleton<IContainerImages, ContainerImages>();
            services.AddSingleton<ISandbox, IncusSandbox>();
            services.AddSingleton<IIsolation, Isolation>();
        }

        services.AddSingleton<IProviderCli, ProviderCli>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IResources, Resources>();
        services.AddSingleton<IMemoryGauge>(provider => new MemoryGauge(provider.GetRequiredService<IResources>(), provider.GetService<IIncus>()));
        services.AddSingleton<IUseMeter>(provider => new UseMeter(provider.GetRequiredService<IMemoryGauge>(), provider.GetRequiredService<ISandbox>(), provider.GetService<IIncus>()));
        services.AddSingleton<ISignInFolders, SignInFolders>();
        services.AddSingleton<IProviderAccounts, ProviderAccounts>();
        services.AddSingleton<IEngine>(provider => new EngineRouter(
            options,
            new LiveAiEngine(options, provider.GetRequiredService<IDataFiles>(), provider.GetRequiredService<ISettingsStore>(), provider.GetRequiredService<IProviderCli>(), provider.GetRequiredService<ISignInFolders>()),
            new StandInEngine(provider.GetRequiredService<IDataFiles>())));
        services.AddSingleton<IEventLog, EventLog>();
        services.AddSingleton<IJobFiles, JobFiles>();
        services.AddSingleton<WorkJob>();
        services.AddSingleton<IMergePrompts, MergePrompts>();
        services.AddSingleton<ILocalUpdates, LocalUpdates>();
        services.AddSingleton<ScriptJob>();
        services.AddSingleton<IJobQueue>(provider => new JobQueue(
            provider.GetRequiredService<IDataFiles>(),
            provider.GetRequiredService<IEventLog>(),
            job => job switch
            {
                { Script: not null } => provider.GetRequiredService<ScriptJob>(),
                _ => provider.GetRequiredService<WorkJob>()
            },
            provider.GetRequiredService<ILogger<JobQueue>>(),
            provider.GetRequiredService<IMemoryGauge>()));
        services.AddSingleton<IWaveReader, WaveReader>();
        services.AddSingleton<ISpeech, Speech>();
        services.AddSingleton<IRequestGroup, JobRequests>();
        services.AddSingleton<IEngineAsker, EngineAsker>();
        services.AddSingleton<IImageMaker>(_ => new ImageMaker(new HttpClient { Timeout = TimeSpan.FromMinutes(10) }));
        services.AddSingleton<IRequestGroup, SystemRequests>();
        services.AddSingleton<IRequestGroup, StoreRequests>();
        services.AddSingleton<IRoutes, Routes>();
        services.AddHostedService<WorkerLifetime>();

        WebApplication app = builder.Build();
        app.MapPost($"/{WorkerEnvironment.Rpc}{{name}}", async (string name, HttpContext context, IRoutes routes, ILogger<Routes> logger) =>
        {
            try
            {
                object answer = await routes.Answer(name, context.Request.Body, context.RequestAborted);
                return Results.Json(answer, DevJson.Options);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                if (exception is not WorkerException)
                {
                    logger.LogError(exception, "The request {Name} failed.", name);
                }

                return Results.Json(new Dictionary<string, string> { ["error"] = exception.Message }, DevJson.Options, statusCode: 400);
            }
        });
        app.MapPost($"/{WorkerEnvironment.Source}", WriteSource);

        if (!options.IsRunner)
        {
            app.Services.GetRequiredService<IGitServer>().Clear();
            app.MapPost($"/{WorkerEnvironment.GitRefs}", AdvertiseRefs);
            app.MapPost($"/{WorkerEnvironment.GitUpload}", UploadPack);
        }

        return app;
    }

    private static async Task AdvertiseRefs(GitView view, HttpContext context, IOpenSuites open, IGitServer server, ILogger<Routes> logger)
    {
        CancellationToken cancellation = context.RequestAborted;
        await Git(context, logger, async () => await server.Advertise(await Served(view, open, server, cancellation), view, context.Response.Body, cancellation));
    }

    // The request is what names the refs, then what git sent, whose size the server limits.
    private static async Task UploadPack(HttpContext context, IOpenSuites open, IGitServer server, ILogger<Routes> logger)
    {
        CancellationToken cancellation = context.RequestAborted;

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = null;
        }

        await Git(context, logger, async () =>
        {
            byte[] length = new byte[4];
            await context.Request.Body.ReadExactlyAsync(length, cancellation);
            int count = BinaryPrimitives.ReadInt32BigEndian(length);
            byte[] json = new byte[count is > 0 and <= 32 * 1024 * 1024 ? count : throw new WorkerException("The request cannot be read.")];
            await context.Request.Body.ReadExactlyAsync(json, cancellation);
            GitView view = JsonSerializer.Deserialize<GitView>(json, DevJson.Options) ?? throw new WorkerException("The request is empty.");
            await server.Upload(await Served(view, open, server, cancellation), view, context.Request.Body, context.Response.Body, cancellation);
        });
    }

    private static async Task<SuiteSpace> Served(GitView view, IOpenSuites open, IGitServer server, CancellationToken cancellation)
    {
        SuiteSpace space = await open.Open(view.Suite, false, cancellation);
        return server.Exists(space, view.ProductId) ? space : await open.Open(view.Suite, true, cancellation);
    }

    // What was begun cannot be taken back, so a failure after that only shows as an answer cut off.
    private static async Task Git(HttpContext context, ILogger<Routes> logger, Func<Task> serve)
    {
        context.Response.ContentType = "application/octet-stream";

        try
        {
            await serve();
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Serving a repository failed.");

            if (context.Response.HasStarted)
            {
                context.Abort();
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException)
        {
        }
    }

    // Content goes back as bytes; a suite is opened once for the many files one run fetches, and again when that fails.
    private static async Task WriteSource(ReadSource request, HttpContext context, ISandbox sandbox, ISourceStore sources, IOpenSuites open)
    {
        CancellationToken cancellation = context.RequestAborted;
        SuiteSpace space = await open.Open(request.Suite, false, cancellation);
        context.Response.ContentType = "application/octet-stream";

        if (await sources.Read(space, request, context.Response.Body, cancellation))
        {
            return;
        }

        if (!context.Response.HasStarted && await sources.Read(await open.Open(request.Suite, true, cancellation), request, context.Response.Body, cancellation))
        {
            return;
        }

        if (context.Response.HasStarted)
        {
            context.Abort();
        }
        else
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }
}
