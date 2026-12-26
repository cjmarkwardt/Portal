namespace Markwardt.Portal;

/// <summary>
/// Restarting the portal, which is when queued updates take effect.
/// </summary>
internal interface IRestart
{
    /// <summary>Gets a value indicating whether a restart was asked for.</summary>
    bool IsRequested { get; }

    /// <summary>Stops the portal, to be started again.</summary>
    void Request();
}

/// <inheritdoc />
internal sealed class Restart(IHostApplicationLifetime lifetime) : IRestart
{
    /// <inheritdoc />
    public bool IsRequested { get; private set; }

    /// <inheritdoc />
    public void Request()
    {
        IsRequested = true;
        lifetime.StopApplication();
    }
}
