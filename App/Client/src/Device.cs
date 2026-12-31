namespace Markwardt.Portal.Client;

/// <summary>
/// What only the browser can do: passkeys, and cutting a picture square.
/// </summary>
internal interface IDevice
{
    /// <summary>Tells whether this browser knows passkeys.</summary>
    Task<bool> HasPasskeys();

    /// <summary>Makes a passkey, or returns <see langword="null" /> when the user thought better of it.</summary>
    Task<PasskeyAnswer?> CreatePasskey(PasskeyChallenge challenge);

    /// <summary>Signs with a passkey, or returns <see langword="null" /> when the user thought better of it.</summary>
    Task<PasskeyAnswer?> UsePasskey(PasskeyChallenge challenge);

    /// <summary>Cuts the picture chosen in a file input square and makes it small, or returns <see langword="null" /> when it is none.</summary>
    Task<byte[]?> Square(ElementReference input);
}

/// <inheritdoc />
internal sealed class Device(IJSRuntime script) : IDevice, IAsyncDisposable
{
    private IJSObjectReference? module;

    /// <inheritdoc />
    public async Task<bool> HasPasskeys()
        => await (await Module()).InvokeAsync<bool>("hasPasskeys");

    /// <inheritdoc />
    public Task<PasskeyAnswer?> CreatePasskey(PasskeyChallenge challenge)
        => Answer("createPasskey", challenge);

    /// <inheritdoc />
    public Task<PasskeyAnswer?> UsePasskey(PasskeyChallenge challenge)
        => Answer("usePasskey", challenge);

    /// <inheritdoc />
    public async Task<byte[]?> Square(ElementReference input)
        => await (await Module()).InvokeAsync<byte[]?>("square", input);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.DisposeAsync();
        }
    }

    private async Task<PasskeyAnswer?> Answer(string function, PasskeyChallenge challenge)
    {
        try
        {
            return await (await Module()).InvokeAsync<string?>(function, challenge.Options) is { } credential
                ? new PasskeyAnswer { State = challenge.State, Credential = credential }
                : null;
        }
        catch (JSException)
        {
            throw new ApiException("This browser could not use a passkey.");
        }
    }

    private async Task<IJSObjectReference> Module()
        => module ??= await script.InvokeAsync<IJSObjectReference>("import", "./js/account.js");
}
