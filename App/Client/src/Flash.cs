namespace Markwardt.Portal.Client;

/// <summary>
/// The outcome of the last action, shown once above what the dialog shows.
/// </summary>
internal interface IFlash
{
    /// <summary>Tells that <see cref="Current" /> changed.</summary>
    event Action? Changed;

    /// <summary>Gets what is shown.</summary>
    Reply? Current { get; }

    /// <summary>Shows an outcome, or nothing.</summary>
    void Show(Reply? reply);

    /// <summary>Keeps an outcome to be shown where the app goes next.</summary>
    void Next(Reply reply);

    /// <summary>Tells that the app went elsewhere: what was shown goes, and what was kept appears.</summary>
    void Move();
}

/// <inheritdoc />
internal sealed class Flash : IFlash
{
    private Reply? next;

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

    /// <inheritdoc />
    public void Next(Reply reply)
        => next = reply;

    /// <inheritdoc />
    public void Move()
    {
        Show(next);
        next = null;
    }
}
