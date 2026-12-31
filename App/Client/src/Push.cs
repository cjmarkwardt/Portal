namespace Markwardt.Portal.Client;

/// <summary>
/// Push in this browser, at the address the page is at: the one switch for notices and messages.
/// </summary>
internal interface IPush
{
    /// <summary>Tells whether push is on here, or <see langword="null" /> where the browser does not know push.</summary>
    Task<bool?> IsOn(CancellationToken cancellation = default);

    /// <summary>Turns push on or off here.</summary>
    /// <param name="on">Whether it is to be on.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <exception cref="ApiException">The browser or the portal would not.</exception>
    Task Set(bool on, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Push(IJSRuntime script, IPortalApi api) : IPush, IAsyncDisposable
{
    private IJSObjectReference? module;

    /// <inheritdoc />
    public async Task<bool?> IsOn(CancellationToken cancellation = default)
    {
        if (!await (await Module(cancellation)).InvokeAsync<bool>("canPush", cancellation))
        {
            return null;
        }

        return await Current(cancellation) is { } subscription && (await api.Post<PushStateView>("_portal/notices/push/state", subscription, cancellation)).On;
    }

    /// <inheritdoc />
    public async Task Set(bool on, CancellationToken cancellation = default)
    {
        if (!on)
        {
            if (await Current(cancellation) is { } old)
            {
                await Ask("_portal/notices/push/off", old, cancellation);
            }

            await (await Module(cancellation)).InvokeVoidAsync("unsubscribe", cancellation);
            return;
        }

        PushKeyView key = await api.Get<PushKeyView>("_portal/notices/push", cancellation);
        PushRequest? made;
        try
        {
            made = await (await Module(cancellation)).InvokeAsync<PushRequest?>("subscribe", cancellation, key.Key);
        }
        catch (JSException)
        {
            throw new ApiException("This browser could not turn push on.");
        }

        await Ask("_portal/notices/push", made ?? throw new ApiException("The browser does not allow notifications from this site."), cancellation);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.DisposeAsync();
        }
    }

    private async Task Ask(string path, PushRequest subscription, CancellationToken cancellation = default)
    {
        Reply reply = await api.Post(path, subscription, cancellation);
        if (reply.IsError)
        {
            throw new ApiException(reply.Message ?? "That did not work.");
        }
    }

    private async Task<PushRequest?> Current(CancellationToken cancellation = default)
        => await (await Module(cancellation)).InvokeAsync<PushRequest?>("subscription", cancellation);

    private async Task<IJSObjectReference> Module(CancellationToken cancellation = default)
        => module ??= await script.InvokeAsync<IJSObjectReference>("import", cancellation, "./js/subscription.js");
}
