namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What the browser does: recording, push messages and the clipboard.
/// </summary>
internal interface IDevScripts
{
    /// <summary>Starts recording from the microphone.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    Task Record(CancellationToken cancellation = default);

    /// <summary>Stops recording and returns it as 16 kHz mono WAV.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The recording.</returns>
    Task<ReadOnlyMemory<byte>> Stop(CancellationToken cancellation = default);

    /// <summary>Drops a recording under way.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    Task Discard(CancellationToken cancellation = default);

    /// <summary>Returns this browser's push subscription, or null.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The subscription.</returns>
    Task<Subscribe?> Subscription(CancellationToken cancellation = default);

    /// <summary>Turns push messages on in this browser.</summary>
    /// <param name="key">The server's public key.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The subscription to tell the server.</returns>
    Task<Subscribe> Subscribe(string key, CancellationToken cancellation = default);

    /// <summary>Turns push messages off in this browser.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The address that was subscribed, or null.</returns>
    Task<string?> Unsubscribe(CancellationToken cancellation = default);

    /// <summary>Copies a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task Copy(string text, CancellationToken cancellation = default);

    /// <summary>Scrolls to an element.</summary>
    /// <param name="id">Its identifier.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task Show(string id, CancellationToken cancellation = default);

    /// <summary>Keeps keys pressed in a dialog from doing what the browser would with them.</summary>
    /// <param name="panel">The dialog.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task HoldKeys(ElementReference panel, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class DevScripts(IJSRuntime script) : IDevScripts, IAsyncDisposable
{
    // The file keeps its name from version to version, so a copy a browser still holds would miss what is new in it.
    private readonly string address = $"./js/dev.js?v={typeof(DevScripts).Assembly.ManifestModule.ModuleVersionId:N}";

    private IJSObjectReference? loaded;

    /// <inheritdoc />
    public async Task Record(CancellationToken cancellation = default)
        => await Call("record", cancellation);

    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Stop(CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<byte[]>("stop", cancellation);

    /// <inheritdoc />
    public async Task Discard(CancellationToken cancellation = default)
        => await Call("discard", cancellation);

    /// <inheritdoc />
    public async Task<Subscribe?> Subscription(CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<Subscribe?>("subscription", cancellation);

    /// <inheritdoc />
    public async Task<Subscribe> Subscribe(string key, CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<Subscribe>("subscribe", cancellation, key);

    /// <inheritdoc />
    public async Task<string?> Unsubscribe(CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<string?>("unsubscribe", cancellation);

    /// <inheritdoc />
    public async Task Copy(string text, CancellationToken cancellation = default)
        => await Call("copy", cancellation, text);

    /// <inheritdoc />
    public async Task Show(string id, CancellationToken cancellation = default)
        => await Call("show", cancellation, id);

    /// <inheritdoc />
    public async Task HoldKeys(ElementReference panel, CancellationToken cancellation = default)
        => await Call("holdKeys", cancellation, panel);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (loaded is not null)
        {
            await loaded.DisposeAsync();
        }
    }

    private async Task Call(string name, CancellationToken cancellation = default, params object?[] arguments)
        => await (await Module(cancellation)).InvokeVoidAsync(name, cancellation, arguments);

    private async Task<IJSObjectReference> Module(CancellationToken cancellation = default)
        => loaded ??= await script.InvokeAsync<IJSObjectReference>("import", cancellation, address);
}
