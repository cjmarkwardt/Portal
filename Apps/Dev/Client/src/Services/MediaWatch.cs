namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Hears whether the window matches a media query; disposing it stops listening.
/// </summary>
internal interface IMediaWatch : IAsyncDisposable
{
    /// <summary>Takes whether the window matches. The browser calls it.</summary>
    /// <param name="matches">Whether it matches.</param>
    void Matched(bool matches);
}

/// <inheritdoc />
internal sealed class MediaWatch(Action<bool> changed) : IMediaWatch
{
    private DotNetObjectReference<MediaWatch>? self;

    private IJSObjectReference? listener;

    /// <summary>Starts listening.</summary>
    /// <param name="module">The script that listens.</param>
    /// <param name="query">The media query.</param>
    /// <param name="cancellation">Ends the wait.</param>
    public async Task Start(IJSObjectReference module, string query, CancellationToken cancellation = default)
    {
        self = DotNetObjectReference.Create(this);
        listener = await module.InvokeAsync<IJSObjectReference>("watch", cancellation, query, self);
    }

    /// <inheritdoc />
    [JSInvokable]
    public void Matched(bool matches)
        => changed(matches);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (listener is not null)
        {
            await listener.InvokeVoidAsync("stop");
            await listener.DisposeAsync();
        }

        self?.Dispose();
    }
}
