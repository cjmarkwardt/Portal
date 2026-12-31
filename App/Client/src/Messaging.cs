namespace Markwardt.Portal.Client;

/// <summary>
/// What only the browser can do for messages: sending files straight from disk, and push.
/// </summary>
internal interface IMessaging
{
    /// <summary>Uploads the files chosen in a file input for a message to an account.</summary>
    Task<UploadOutcome> Upload(ElementReference input, string to, long limit);

    /// <summary>Scrolls a list to its end.</summary>
    Task ToEnd(ElementReference element);

    /// <summary>Tells whether this browser knows push.</summary>
    Task<bool> CanPush();

    /// <summary>Gets this browser's push subscription, when it has one.</summary>
    Task<PushRequest?> Subscription();

    /// <summary>Subscribes this browser with the portal's key, or returns <see langword="null" /> when the user says no.</summary>
    /// <exception cref="ApiException">The browser could not.</exception>
    Task<PushRequest?> Subscribe(string key);

    /// <summary>Ends this browser's subscription.</summary>
    Task Unsubscribe();
}

/// <inheritdoc />
internal sealed class Messaging(IJSRuntime script) : IMessaging, IAsyncDisposable
{
    private IJSObjectReference? module;

    /// <inheritdoc />
    public async Task<UploadOutcome> Upload(ElementReference input, string to, long limit)
        => await (await Module()).InvokeAsync<UploadOutcome>("upload", input, to, limit);

    /// <inheritdoc />
    public async Task ToEnd(ElementReference element)
        => await (await Module()).InvokeVoidAsync("toEnd", element);

    /// <inheritdoc />
    public async Task<bool> CanPush()
        => await (await Module()).InvokeAsync<bool>("canPush");

    /// <inheritdoc />
    public async Task<PushRequest?> Subscription()
        => await (await Module()).InvokeAsync<PushRequest?>("subscription");

    /// <inheritdoc />
    public async Task<PushRequest?> Subscribe(string key)
    {
        try
        {
            return await (await Module()).InvokeAsync<PushRequest?>("subscribe", key);
        }
        catch (JSException)
        {
            throw new ApiException("This browser could not turn notifications on.");
        }
    }

    /// <inheritdoc />
    public async Task Unsubscribe()
        => await (await Module()).InvokeVoidAsync("unsubscribe");

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.DisposeAsync();
        }
    }

    private async Task<IJSObjectReference> Module()
        => module ??= await script.InvokeAsync<IJSObjectReference>("import", "./js/messages.js");
}
