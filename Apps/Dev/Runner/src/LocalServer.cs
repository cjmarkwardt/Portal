namespace Markwardt.Portal.Dev.Runner;

/// <summary>What Dev's pages ask of the runner of the computer they are open on.</summary>
internal interface ILocalDesk
{
    /// <summary>Says how the runner is, and updates it when the page knows of a newer one.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>How it is.</returns>
    Task<LocalStatus> Status(GetLocalStatus request, CancellationToken cancellation = default);

    /// <summary>Registers the computer to the account a code came from.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The registration.</returns>
    Task<IdResult> Register(LocalRegister request, CancellationToken cancellation = default);

    /// <summary>Takes a run the page hands over and starts it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once it has started.</returns>
    Task<Done> Start(LocalRun request, CancellationToken cancellation = default);

    /// <summary>Stops a run that goes on here.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once told to stop.</returns>
    Task<Done> Stop(LocalStop request, CancellationToken cancellation = default);

    /// <summary>Lists what runs of a change left here that is not among its files.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What is there.</returns>
    Task<LocalListing> Files(GetLocalFiles request, CancellationToken cancellation = default);

    /// <summary>Reads one of those files.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What is shown of it.</returns>
    Task<FileContent> ReadFile(GetLocalFile request, CancellationToken cancellation = default);

    /// <summary>Copies one of those files into the downloads folder.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The name it has there.</returns>
    Task<LocalSaved> SaveFile(LocalSaveFile request, CancellationToken cancellation = default);

    /// <summary>Limits what local engines' work may use of the computer.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once set.</returns>
    Task<Done> Limit(LocalSetLimits request, CancellationToken cancellation = default);

    /// <summary>Says what of the computer local engines' work uses now.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What is in use.</returns>
    Task<LocalUse> Use(CancellationToken cancellation = default);

    /// <summary>Sets up what local engines are isolated by.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>How far it got.</returns>
    Task<IsolationSetup> SetUp(CancellationToken cancellation = default);
}

/// <summary>Listens on this computer alone for Dev's pages.</summary>
internal interface ILocalServer
{
    /// <summary>Listens on the first free of the known ports.</summary>
    /// <param name="desk">Answers what is asked.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What stops it, or nothing where every port is taken.</returns>
    Task<IAsyncDisposable?> Start(ILocalDesk desk, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="address">Where Dev is, whose pages alone are answered.</param>
/// <param name="callers">Says who is connecting.</param>
/// <param name="ports">The ports to try.</param>
/// <param name="log">Says what goes wrong.</param>
internal sealed class LocalServer(IDevAddress address, ILocalCallers callers, IReadOnlyList<int> ports, TextWriter log) : ILocalServer
{
    private readonly long requestLimit = 64 * 1024;

    /// <inheritdoc />
    public async Task<IAsyncDisposable?> Start(ILocalDesk desk, CancellationToken cancellation = default)
    {
        foreach (int port in ports)
        {
            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
            builder.Logging.ClearProviders();
            builder.Services.AddSingleton<IHostLifetime, EmbeddedLifetime>();
            builder.WebHost.ConfigureKestrel(kestrel =>
            {
                kestrel.Limits.MaxRequestBodySize = requestLimit;
                kestrel.Listen(IPAddress.Loopback, port);
            });
            WebApplication app = builder.Build();
            app.Run(context => Handle(context, desk, port));
            try
            {
                await app.StartAsync(cancellation);
                return app;
            }
            catch (IOException)
            {
                await app.DisposeAsync();
            }
        }

        log.WriteLine($"{DateTimeOffset.Now:u} No port is free for Dev's pages to reach the runner on.");
        return null;
    }

    private async Task Handle(HttpContext context, ILocalDesk desk, int port)
    {
        HttpRequest request = context.Request;
        HttpResponse response = context.Response;

        // Only Dev's own pages: the host keeps another name from being pointed here, the origin keeps other sites out.
        bool isHere = request.Host.Value == $"127.0.0.1:{port}" || request.Host.Value == $"localhost:{port}";
        string from = request.Headers.Origin.ToString();

        // A page at an address not known may be Dev's new one, which only Dev, at the old one, can say.
        if (isHere && from.Length > 0 && from != Origin())
        {
            await address.Ask(context.RequestAborted);
        }

        string origin = Origin();
        if (!isHere || from != origin)
        {
            response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        response.Headers.AccessControlAllowOrigin = origin;
        response.Headers.Vary = "Origin";
        response.Headers.CacheControl = "no-store";
        if (HttpMethods.IsOptions(request.Method))
        {
            response.Headers.AccessControlAllowMethods = "POST";
            response.Headers.AccessControlAllowHeaders = "content-type";
            response.Headers["Access-Control-Allow-Private-Network"] = "true";
            response.Headers.AccessControlMaxAge = "600";
            response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        if (!callers.IsOwner(context.Connection.RemotePort, port))
        {
            await Refuse(response, StatusCodes.Status403Forbidden, "The runner on this computer belongs to another of its users.");
            return;
        }

        if (!HttpMethods.IsPost(request.Method) || !request.HasJsonContentType())
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        try
        {
            CancellationToken cancellation = context.RequestAborted;
            object answer = request.Path.Value?.TrimStart('/') switch
            {
                nameof(GetLocalStatus) => await desk.Status(await Read<GetLocalStatus>(request, cancellation), cancellation),
                nameof(LocalRegister) => await desk.Register(await Read<LocalRegister>(request, cancellation), cancellation),
                nameof(LocalRun) => await desk.Start(await Read<LocalRun>(request, cancellation), cancellation),
                nameof(LocalStop) => await desk.Stop(await Read<LocalStop>(request, cancellation), cancellation),
                nameof(GetLocalFiles) => await desk.Files(await Read<GetLocalFiles>(request, cancellation), cancellation),
                nameof(GetLocalFile) => await desk.ReadFile(await Read<GetLocalFile>(request, cancellation), cancellation),
                nameof(LocalSaveFile) => await desk.SaveFile(await Read<LocalSaveFile>(request, cancellation), cancellation),
                nameof(LocalSetUp) => await desk.SetUp(cancellation),
                nameof(GetLocalUse) => await desk.Use(cancellation),
                nameof(LocalSetLimits) => await desk.Limit(await Read<LocalSetLimits>(request, cancellation), cancellation),
                _ => throw new InvalidOperationException("The runner does not know that request. Update it.")
            };
            await response.WriteAsJsonAsync(answer, answer.GetType(), DevJson.Options, cancellation);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            await Refuse(response, StatusCodes.Status400BadRequest, exception.Message);
        }
    }

    private string Origin()
        => new Uri(address.Url).GetLeftPart(UriPartial.Authority);

    private async Task<T> Read<T>(HttpRequest request, CancellationToken cancellation = default)
        => await JsonSerializer.DeserializeAsync<T>(request.Body, DevJson.Options, cancellation) ?? throw new JsonException("The request is empty.");

    private Task Refuse(HttpResponse response, int status, string message)
    {
        response.StatusCode = status;
        response.ContentType = "text/plain; charset=utf-8";
        return response.WriteAsync(message);
    }
}
