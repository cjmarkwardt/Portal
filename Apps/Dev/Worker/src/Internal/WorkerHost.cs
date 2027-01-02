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
        services.AddSingleton<IFolders, Folders>();
        services.AddSingleton<ILfsNames, LfsNames>();
        services.AddSingleton<ITreeWriter, TreeWriter>();
        services.AddSingleton<IPushStore, PushStore>();
        services.AddSingleton<IStateStore, StateStore>();
        services.AddSingleton<IChangeBranches, ChangeBranches>();
        services.AddSingleton<ITreeReader, TreeReader>();
        services.AddSingleton<ITreeSearch, TreeSearch>();
        services.AddSingleton<IDifferences, Differences>();
        services.AddSingleton<ITreeZip, TreeZip>();
        services.AddSingleton<IActionsReader, ActionsReader>();
        services.AddSingleton<IRemovalGate, RemovalGate>();
        services.AddSingleton<IFileKeeper, FileKeeper>();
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
        services.AddSingleton<ISetupFolders, SetupFolders>();
        services.AddSingleton<ILfsStates, LfsStates>();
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

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IResources, Resources>();
        services.AddSingleton<IMemoryGauge>(provider => new MemoryGauge(provider.GetRequiredService<IResources>(), provider.GetService<IIncus>()));
        services.AddSingleton<IUseMeter>(provider => new UseMeter(provider.GetRequiredService<IMemoryGauge>(), provider.GetRequiredService<ISandbox>(), provider.GetService<IIncus>()));
        services.AddSingleton<IFileProgram, FileProgram>();
        services.AddSingleton<IWorkplaces, Workplaces>();
        services.AddSingleton<IPrompters, Prompters>();
        services.AddSingleton<IProviderAccounts, ProviderAccounts>();
        services.AddSingleton<IEngine, LiveAiEngine>();
        services.AddSingleton<IEventLog, EventLog>();
        services.AddSingleton<IJournalDesk, JournalDesk>();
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
        services.AddSingleton<ISpeechReader>(_ => new SpeechReader(Path.Combine(options.Data, "models")));
        services.AddSingleton<IRequestGroup, JobRequests>();
        services.AddSingleton<IEngineAsker, EngineAsker>();
        services.AddSingleton<IChangeAsker, ChangeAsker>();
        services.AddSingleton<IImageServices, ImageServices>();
        services.AddSingleton<IRequestGroup, SystemRequests>();
        services.AddSingleton<IRequestGroup, StoreRequests>();
        services.AddSingleton<IRoutes, Routes>();
        services.AddHostedService<WorkerLifetime>();
        services.AddHostedService<EarlierConversations>();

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
        app.MapPost($"/{WorkerEnvironment.Zip}", WriteZip);
        app.MapPost($"/{WorkerEnvironment.File}", WriteFile);

        if (!options.IsRunner)
        {
            app.Services.GetRequiredService<IGitServer>().Clear();
            app.MapPost($"/{WorkerEnvironment.GitRefs}", AdvertiseRefs);
            app.MapPost($"/{WorkerEnvironment.GitUpload}", UploadPack);
        }

        if (options.IsRunner || options.IsDirect)
        {
            app.MapPost($"/{WorkerEnvironment.State}", (HttpContext context, IOpenSuites open, IStateStore states) => Taken<TakeState>(context, async request => await states.Take(await open.Open(request.Suite, false, context.RequestAborted), request, context.Request.Body, context.RequestAborted)));
            app.MapPost($"/{WorkerEnvironment.Lfs}", (HttpContext context, IOpenSuites open, IStateStore states) => Taken<TakeLfs>(context, async request => await states.Take(await open.Open(request.Suite, false, context.RequestAborted), request, context.Request.Body, context.RequestAborted)));
            app.MapPost($"/{WorkerEnvironment.Part}", ReadPart);
        }

        return app;
    }

    // The request is the length of its JSON in four bytes, the JSON, then what it is about, whose size nothing limits.
    private static async Task<T> Framed<T>(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = null;
        }

        byte[] length = new byte[4];
        await context.Request.Body.ReadExactlyAsync(length, cancellation);
        int count = BinaryPrimitives.ReadInt32BigEndian(length);
        byte[] json = new byte[count is > 0 and <= 32 * 1024 * 1024 ? count : throw new WorkerException("The request cannot be read.")];
        await context.Request.Body.ReadExactlyAsync(json, cancellation);
        return JsonSerializer.Deserialize<T>(json, DevJson.Options) ?? throw new WorkerException("The request is empty.");
    }

    private static async Task<IResult> Taken<T>(HttpContext context, Func<T, Task> take)
    {
        try
        {
            await take(await Framed<T>(context));
            return Results.Json(new Done(), DevJson.Options);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Results.Json(new Dictionary<string, string> { ["error"] = exception.Message }, DevJson.Options, statusCode: 400);
        }
    }

    private static async Task ReadPart(ReadPart request, HttpContext context, IOpenSuites open, IStateStore states)
    {
        context.Response.ContentType = "application/octet-stream";

        try
        {
            await states.Read(await open.Open(request.Suite, false, context.RequestAborted), request, context.Response.Body, context.RequestAborted);
        }
        catch (WorkerException) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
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

        await Git(context, logger, async () =>
        {
            GitView view = await Framed<GitView>(context);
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

    // A state that is not there is refused before anything is written.
    private static async Task WriteZip(ZipTree request, HttpContext context, IOpenSuites open, IRepositoryStore repositories, ITreeZip zip, ILogger<Routes> logger)
    {
        CancellationToken cancellation = context.RequestAborted;
        await Git(context, logger, async () =>
        {
            SuiteSpace space = await open.Open(request.Suite, true, cancellation);
            string commit = await repositories.Resolve(space, request.Tree, cancellation);
            await zip.Write(space, request.Tree.ProductId, commit, context.Response.Body, cancellation);
        });
    }

    private static async Task WriteFile(ReadTreeFile request, HttpContext context, IOpenSuites open, ITreeReader reader, ILogger<Routes> logger)
    {
        CancellationToken cancellation = context.RequestAborted;
        await Git(context, logger, async () => await reader.Write(await open.Open(request.Suite, true, cancellation), request, context.Response.Body, cancellation));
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
