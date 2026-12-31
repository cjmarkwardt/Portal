namespace Markwardt.Portal.Dev;

/// <summary>The handlers of the web app's requests, by request type.</summary>
internal interface IRpc
{
    /// <summary>Handles a request that waits for things outside the state.</summary>
    /// <param name="handler">The handler.</param>
    void Add<TRequest, TResponse>(Func<TRequest, Caller, CancellationToken, Task<TResponse>> handler)
        where TRequest : IRequest<TResponse>;

    /// <summary>Handles a request within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="handler">The handler.</param>
    void Run<TRequest, TResponse>(Func<TRequest, Caller, TResponse> handler)
        where TRequest : IRequest<TResponse>;

    /// <summary>Handles a request that answers with nothing within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="handler">The handler.</param>
    void Do<TRequest>(Action<TRequest, Caller> handler)
        where TRequest : IRequest<Done>;

    /// <summary>Answers a request.</summary>
    /// <param name="name">The request's type name.</param>
    /// <param name="json">The request.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The answer.</returns>
    Task<object> Handle(string name, string json, Caller caller, CancellationToken cancellation = default);

    /// <summary>Answers a request given as an object.</summary>
    /// <param name="request">The request.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The answer.</returns>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, Caller caller, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Rpc : IRpc
{
    private readonly Dictionary<string, Func<string, Caller, CancellationToken, Task<object>>> handlers = [];
    private readonly IStore store;
    private readonly IPeople people;
    private readonly IAccess access;
    private readonly IMaintenance maintenance;

    /// <summary>Collects the handlers.</summary>
    /// <param name="store">The state.</param>
    /// <param name="people">The users.</param>
    /// <param name="access">Takes on the role the caller asks to be seen with.</param>
    /// <param name="groups">The handlers.</param>
    /// <param name="maintenance">Says when nothing is to be read or changed.</param>
    public Rpc(IStore store, IPeople people, IAccess access, IEnumerable<IHandlers> groups, IMaintenance maintenance)
    {
        this.store = store;
        this.people = people;
        this.access = access;
        this.maintenance = maintenance;
        foreach (IHandlers group in groups)
        {
            group.Register(this);
        }
    }

    /// <inheritdoc />
    public void Add<TRequest, TResponse>(Func<TRequest, Caller, CancellationToken, Task<TResponse>> handler)
        where TRequest : IRequest<TResponse>
        => handlers.Add(typeof(TRequest).Name, async (json, caller, cancellation) =>
        {
            TRequest request = JsonSerializer.Deserialize<TRequest>(json, DevJson.Options) ?? throw new DevException("The request is empty.");
            return (await handler(request, caller, cancellation))!;
        });

    /// <inheritdoc />
    public void Run<TRequest, TResponse>(Func<TRequest, Caller, TResponse> handler)
        where TRequest : IRequest<TResponse>
        => Add<TRequest, TResponse>((request, caller, cancellation) => store.Run(() => handler(request, caller), cancellation));

    /// <inheritdoc />
    public void Do<TRequest>(Action<TRequest, Caller> handler)
        where TRequest : IRequest<Done>
        => Run<TRequest, Done>((request, caller) =>
        {
            handler(request, caller);
            return new();
        });

    /// <inheritdoc />
    public async Task<object> Handle(string name, string json, Caller caller, CancellationToken cancellation = default)
    {
        if (!handlers.TryGetValue(name, out Func<string, Caller, CancellationToken, Task<object>>? handler))
        {
            throw DevException.Missing("The request");
        }

        if (maintenance.IsOn)
        {
            throw new DevException("The portal is in maintenance. Try again shortly.", 503);
        }

        await people.Refresh(caller.User, cancellation);
        access.Apply(caller);
        return await handler(json, caller, cancellation);
    }

    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, Caller caller, CancellationToken cancellation = default)
        => (TResponse)await Handle(request.GetType().Name, JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), caller, cancellation);
}
