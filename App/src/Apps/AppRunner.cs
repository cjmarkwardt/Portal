namespace Markwardt.Portal;

/// <summary>
/// Runs apps and starts them again when they crash.
/// </summary>
internal interface IAppRunner
{
    /// <summary>Starts an app, or restarts it with the new details.</summary>
    Task Start(AppLaunch launch, CancellationToken cancellation = default);

    /// <summary>Stops an app and leaves it stopped.</summary>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Stops an app and forgets it.</summary>
    Task Remove(string id, CancellationToken cancellation = default);

    /// <summary>Tells what an app is doing.</summary>
    Task<AppState> State(string id, CancellationToken cancellation = default);
}
