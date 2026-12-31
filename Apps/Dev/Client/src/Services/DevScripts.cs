namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What the browser does: recording, push messages and the clipboard.
/// </summary>
internal interface IDevScripts
{
    /// <summary>Keeps the lower role taken on, which the server goes by for this browser.</summary>
    /// <param name="assumption">The role, or null to go back to one's own.</param>
    /// <param name="cancellation">Cancels the call.</param>
    /// <returns>A task.</returns>
    Task Assume(Assumption? assumption, CancellationToken cancellation = default);

    /// <summary>What the computer the browser is on runs, as far as a runner goes.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>linux, windows or other.</returns>
    Task<string> Platform(CancellationToken cancellation = default);

    /// <summary>Whether the person told the browser not to let pages reach programs on this computer.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether so.</returns>
    Task<bool> IsLoopbackBlocked(CancellationToken cancellation = default);

    /// <summary>Whether the page can be seen, rather than being in a tab or window that is hidden.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether so.</returns>
    Task<bool> IsVisible(CancellationToken cancellation = default);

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

    /// <summary>Tells whether the window matches a media query, now and whenever that changes.</summary>
    /// <param name="query">The media query.</param>
    /// <param name="changed">Takes whether it matches.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What to dispose to stop listening.</returns>
    Task<IAsyncDisposable> Watch(string query, Action<bool> changed, CancellationToken cancellation = default);

    /// <summary>Keeps an element scrolled to its end as what is in it grows, while it is at its end.</summary>
    /// <param name="element">The element.</param>
    /// <param name="fromEnd">Whether to go to its end first.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task Follow(ElementReference element, bool fromEnd, CancellationToken cancellation = default);

    /// <summary>Lets the panes of an element be resized by their separators, and keeps the widths chosen in this browser.</summary>
    /// <param name="element">The element holding the panes.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task Resizable(ElementReference element, CancellationToken cancellation = default);

    /// <summary>Places a menu above what opened it, within the window, where the window is wide.</summary>
    /// <param name="menu">The menu.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task Float(ElementReference menu, CancellationToken cancellation = default);

    /// <summary>Scrolls an element to its end.</summary>
    /// <param name="element">The element.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task ToEnd(ElementReference element, CancellationToken cancellation = default);

    /// <summary>Has Enter in a form's text box send the form, and Shift+Enter start a new line.</summary>
    /// <param name="form">The form.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task SubmitOnEnter(ElementReference form, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class DevScripts(IJSRuntime script) : IDevScripts, IAsyncDisposable
{
    // The file keeps its name from version to version, so a copy a browser still holds would miss what is new in it.
    private readonly string address = $"./js/dev.js?v={typeof(DevScripts).Assembly.ManifestModule.ModuleVersionId:N}";

    private IJSObjectReference? loaded;

    /// <inheritdoc />
    public async Task Assume(Assumption? assumption, CancellationToken cancellation = default)
        => await Call("assume", cancellation, DevRoutes.AssumptionCookie, assumption?.Write());

    /// <inheritdoc />
    public async Task<string> Platform(CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<string>("platform", cancellation);

    /// <inheritdoc />
    public async Task<bool> IsLoopbackBlocked(CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<bool>("isLoopbackBlocked", cancellation);

    /// <inheritdoc />
    public async Task<bool> IsVisible(CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<bool>("isVisible", cancellation);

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
    public async Task<IAsyncDisposable> Watch(string query, Action<bool> changed, CancellationToken cancellation = default)
    {
        MediaWatch watch = new(changed);
        await watch.Start(await Module(cancellation), query, cancellation);
        return watch;
    }

    /// <inheritdoc />
    public async Task Follow(ElementReference element, bool fromEnd, CancellationToken cancellation = default)
        => await Call("follow", cancellation, element, fromEnd);

    /// <inheritdoc />
    public async Task Resizable(ElementReference element, CancellationToken cancellation = default)
        => await Call("resizable", cancellation, element);

    /// <inheritdoc />
    public async Task Float(ElementReference menu, CancellationToken cancellation = default)
        => await Call("float", cancellation, menu);

    /// <inheritdoc />
    public async Task ToEnd(ElementReference element, CancellationToken cancellation = default)
        => await Call("toEnd", cancellation, element);

    /// <inheritdoc />
    public async Task SubmitOnEnter(ElementReference form, CancellationToken cancellation = default)
        => await Call("submitOnEnter", cancellation, form);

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
