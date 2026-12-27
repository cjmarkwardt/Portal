namespace Markwardt.Portal.Client;

/// <summary>
/// Who is looking, shared by the frame and the pages.
/// </summary>
internal interface IAccount
{
    /// <summary>Tells that <see cref="Me" /> changed.</summary>
    event Action? Changed;

    /// <summary>Gets who is looking, once known.</summary>
    MeView? Me { get; }

    /// <summary>Gets who is looking, asking the portal when not yet known.</summary>
    Task<MeView> Get(CancellationToken cancellation = default);

    /// <summary>Asks the portal again.</summary>
    Task<MeView> Refresh(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Account(IPortalApi api) : IAccount
{
    private Task<MeView>? asking;

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public MeView? Me { get; private set; }

    /// <inheritdoc />
    public async Task<MeView> Get(CancellationToken cancellation = default)
    {
        asking ??= Refresh(cancellation);
        return Me ?? await asking;
    }

    /// <inheritdoc />
    public async Task<MeView> Refresh(CancellationToken cancellation = default)
    {
        Me = await api.Get<MeView>("api/me", cancellation);
        Changed?.Invoke();
        return Me;
    }
}
