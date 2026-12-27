namespace Markwardt.Portal;

/// <summary>
/// The server of a module's web app: it listens nowhere, and is handed requests by the portal.
/// </summary>
internal interface IModuleServer : IServer
{
    /// <summary>Runs a request through the module's pipeline.</summary>
    Task Process(IFeatureCollection features);
}

/// <inheritdoc />
internal sealed class ModuleServer : IModuleServer
{
    private Func<IFeatureCollection, Task>? process;

    /// <summary>
    /// Initializes a new instance of the <see cref="ModuleServer" /> class.
    /// </summary>
    public ModuleServer()
        => Features.Set<IServerAddressesFeature>(new ServerAddresses());

    /// <inheritdoc />
    public IFeatureCollection Features { get; } = new FeatureCollection();

    /// <inheritdoc />
    public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
        where TContext : notnull
    {
        process = async features =>
        {
            TContext context = application.CreateContext(features);
            Exception? failure = null;

            // A response without a body is only started once the module is done with it, and what the module asked to
            // run then still needs the context. Registered before anything of the module's, this runs after it all.
            features.GetRequiredFeature<IHttpResponseFeature>().OnCompleted(
                _ =>
                {
                    application.DisposeContext(context, failure);
                    return Task.CompletedTask;
                },
                this);
            try
            {
                await application.ProcessRequestAsync(context);
            }
            catch (Exception exception)
            {
                failure = exception;
                throw;
            }
        };
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task Process(IFeatureCollection features)
        => process is { } running ? running(features) : throw new InvalidOperationException("The module has not started.");

    /// <inheritdoc />
    public void Dispose()
        => process = null;

    private sealed class ServerAddresses : IServerAddressesFeature
    {
        public ICollection<string> Addresses { get; } = new List<string>();

        public bool PreferHostingUrls { get; set; }
    }
}
