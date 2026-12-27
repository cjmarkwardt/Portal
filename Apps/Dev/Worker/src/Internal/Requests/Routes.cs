namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The requests the worker answers, by name.
/// </summary>
internal interface IRoutes
{
    /// <summary>Says how a request is answered.</summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <typeparam name="TResponse">The answer.</typeparam>
    /// <param name="handler">Answers it.</param>
    void Add<TRequest, TResponse>(Func<TRequest, CancellationToken, Task<TResponse>> handler)
        where TRequest : IRequest<TResponse>;

    /// <summary>Says how a request that only needs doing is carried out.</summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <param name="handler">Carries it out.</param>
    void Add<TRequest>(Func<TRequest, CancellationToken, Task> handler)
        where TRequest : IRequest<Done>;

    /// <summary>Answers a request.</summary>
    /// <param name="name">The request's type name.</param>
    /// <param name="body">The request as JSON.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="WorkerException">There is no such request or it cannot be read.</exception>
    Task<object> Answer(string name, Stream body, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Routes : IRoutes
{
    private readonly Dictionary<string, Func<Stream, CancellationToken, Task<object>>> handlers = [];

    /// <summary>Fills the routes from the groups of requests.</summary>
    /// <param name="groups">The groups.</param>
    public Routes(IEnumerable<IRequestGroup> groups)
    {
        foreach (IRequestGroup group in groups)
        {
            group.Register(this);
        }
    }

    /// <inheritdoc />
    public void Add<TRequest, TResponse>(Func<TRequest, CancellationToken, Task<TResponse>> handler)
        where TRequest : IRequest<TResponse>
        => handlers.Add(typeof(TRequest).Name, async (body, cancellation) =>
        {
            TRequest request;

            try
            {
                request = await JsonSerializer.DeserializeAsync<TRequest>(body, DevJson.Options, cancellation) ?? throw new WorkerException("The request is empty.");
            }
            catch (JsonException exception)
            {
                throw new WorkerException($"The request cannot be read: {exception.Message}");
            }

            return (await handler(request, cancellation))!;
        });

    /// <inheritdoc />
    public void Add<TRequest>(Func<TRequest, CancellationToken, Task> handler)
        where TRequest : IRequest<Done>
        => Add<TRequest, Done>(async (request, cancellation) =>
        {
            await handler(request, cancellation);
            return new Done();
        });

    /// <inheritdoc />
    public Task<object> Answer(string name, Stream body, CancellationToken cancellation = default)
        => handlers.TryGetValue(name, out Func<Stream, CancellationToken, Task<object>>? handler) ? handler(body, cancellation) : throw new WorkerException($"There is no request {name}.");
}
