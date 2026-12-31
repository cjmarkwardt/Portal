namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Where Dev is. Its subdomain can be changed, and the old one goes on answering, so the runner learns of the new one
/// from Dev itself, at the address it knows, and never from a page.
/// </summary>
internal interface IDevAddress
{
    /// <summary>Gets the address Dev is asked at.</summary>
    string Url { get; }

    /// <summary>Moves to an address Dev gave, once Dev answers there saying the same.</summary>
    /// <param name="url">The address Dev says it is at, or null from a Dev that does not say.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task.</returns>
    Task Follow(string? url, CancellationToken cancellation = default);

    /// <summary>Asks Dev at the known address where it is now, unless that was asked a moment ago.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task.</returns>
    Task Ask(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="url">The address the runner was set up with.</param>
/// <param name="clients">Makes a client of an address that signs in as nothing.</param>
/// <param name="configs">The setup, which keeps the address.</param>
/// <param name="time">The clock.</param>
/// <param name="log">Says what goes wrong.</param>
internal sealed class DevAddress(string url, Func<string, IDevClient> clients, IConfigStore configs, TimeProvider time, TextWriter log) : IDevAddress
{
    private readonly TimeSpan askEvery = TimeSpan.FromSeconds(30);

    // The runner's requests wait long, but this one holds up what else it does.
    private readonly TimeSpan answerWait = TimeSpan.FromSeconds(10);

    // Anything may stand between here and an address that does not answer, which is not tried over and over.
    private readonly TimeSpan triedAgain = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim gate = new(1, 1);

    private volatile string current = url;

    private DateTimeOffset asked = DateTimeOffset.MinValue;

    private (string Url, DateTimeOffset At)? refused;

    /// <inheritdoc />
    public string Url => current;

    /// <inheritdoc />
    public async Task Follow(string? url, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            await Move(url, cancellation);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task Ask(CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            if (time.GetUtcNow() - asked < askEvery)
            {
                return;
            }

            asked = time.GetUtcNow();
            await Move(await Said(current, cancellation), cancellation);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task Move(string? url, CancellationToken cancellation = default)
    {
        if (url is null || Same(url, current) || (refused is { } last && Same(url, last.Url) && time.GetUtcNow() - last.At < triedAgain))
        {
            return;
        }

        // Never from a protected address to an open one.
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address)
            || (address.Scheme != Uri.UriSchemeHttps && address.Scheme != new Uri(current).Scheme)
            || await Said(url, cancellation) is not { } there || !Same(there, url))
        {
            refused = (url, time.GetUtcNow());
            return;
        }

        await configs.Change(saved => saved! with { Url = url }, cancellation);
        log.WriteLine($"{time.GetUtcNow():u} Dev is now at {url}.");
        current = url;
    }

    private async Task<string?> Said(string at, CancellationToken cancellation = default)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(answerWait);
        try
        {
            return (await clients(at).Send(new GetAddress(), limit.Token)).Url;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            log.WriteLine($"{time.GetUtcNow():u} Dev could not be asked its address at {at}. {exception.Message}");
            return null;
        }
    }

    private bool Same(string one, string other)
        => string.Equals(one.TrimEnd('/'), other.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
}
