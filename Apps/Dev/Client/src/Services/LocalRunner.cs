namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// The runner of the computer the page is on, which the page asks directly: Dev cannot reach a computer.
/// </summary>
internal interface ILocalRunner
{
    /// <summary>Looks for a runner on this computer.</summary>
    /// <param name="version">The newest version of the runner, if known.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What was found.</returns>
    Task<LocalRunnerState> Find(string version = "", CancellationToken cancellation = default);

    /// <summary>Asks the runner found.</summary>
    /// <typeparam name="TResponse">The answer.</typeparam>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="DevError">There is no runner, or it refused.</exception>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="scripts">Says what the browser allows.</param>
internal sealed class LocalRunner(IDevScripts scripts) : ILocalRunner, IDisposable
{
    private readonly TimeSpan findLimit = TimeSpan.FromSeconds(3);

    // Its own client: what Dev's requests carry is not for the runner.
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(20) };

    private int? port;

    /// <inheritdoc />
    public void Dispose()
        => http.Dispose();

    /// <inheritdoc />
    public async Task<LocalRunnerState> Find(string version = "", CancellationToken cancellation = default)
    {
        string platform = await scripts.Platform(cancellation);
        if (platform is not ("linux" or "windows"))
        {
            return new() { Platform = platform };
        }

        // The first may be the browser asking the person, which only one question at a time should do.
        foreach (int candidate in port is { } known ? DevRoutes.LocalPorts.Prepend(known).Distinct() : DevRoutes.LocalPorts)
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(findLimit);
            try
            {
                LocalStatus status = await Post(candidate, new GetLocalStatus { Version = version }, limit.Token);
                port = candidate;
                return new() { Platform = platform, Status = status };
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or OperationCanceledException or DevError && !cancellation.IsCancellationRequested)
            {
            }
        }

        port = null;
        return new() { Platform = platform, IsBlocked = await scripts.IsLoopbackBlocked(cancellation) };
    }

    /// <inheritdoc />
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        if (port is null && (await Find(cancellation: cancellation)).Status is null)
        {
            throw new DevError("The runner of this computer does not answer.");
        }

        try
        {
            return await Post(port!.Value, request, cancellation);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            throw new DevError("The runner of this computer does not answer.");
        }
    }

    private async Task<TResponse> Post<TResponse>(int at, IRequest<TResponse> request, CancellationToken cancellation = default)
    {
        using StringContent content = new(JsonSerializer.Serialize(request, request.GetType(), DevJson.Options), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await http.PostAsync($"http://127.0.0.1:{at}/{request.GetType().Name}", content, cancellation);
        string json = await response.Content.ReadAsStringAsync(cancellation);
        if (!response.IsSuccessStatusCode)
        {
            throw new DevError(json.Length is > 0 and < 500 ? json : $"The runner answered {(int)response.StatusCode}.");
        }

        return JsonSerializer.Deserialize<TResponse>(json, DevJson.Options) ?? throw new DevError("The runner gave no answer.");
    }
}
