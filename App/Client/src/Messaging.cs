namespace Markwardt.Portal.Client;

/// <summary>
/// What only the browser can do for messages: sending files straight from disk.
/// </summary>
internal interface IMessaging
{
    /// <summary>Uploads the files chosen in a file input for a message to an account.</summary>
    Task<UploadOutcome> Upload(ElementReference input, string to, long limit);

    /// <summary>Scrolls a list to its end.</summary>
    Task ToEnd(ElementReference element);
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
