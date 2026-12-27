namespace Markwardt.Portal.Client;

/// <summary>
/// The outcome of the last action, shown once above the page.
/// </summary>
internal interface INotices
{
    /// <summary>Tells that <see cref="Current" /> changed.</summary>
    event Action? Changed;

    /// <summary>Gets what is shown.</summary>
    Reply? Current { get; }

    /// <summary>Shows an outcome, or nothing.</summary>
    void Show(Reply? reply);
}

/// <inheritdoc />
internal sealed class Notices : INotices
{
    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public Reply? Current { get; private set; }

    /// <inheritdoc />
    public void Show(Reply? reply)
    {
        Current = reply?.Message is null && reply?.Link is null ? null : reply;
        Changed?.Invoke();
    }
}
