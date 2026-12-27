namespace Markwardt.Portal;

/// <summary>
/// Runs the workers of modules.
/// </summary>
internal interface IWorkerHost
{
    /// <summary>Makes sure a worker runs as described, leaving one that already does.</summary>
    /// <exception cref="PortalException">It could not be started.</exception>
    Task Start(WorkerSpec worker, CancellationToken cancellation = default);

    /// <summary>Stops the worker of a module, if it has one, and keeps it stopped.</summary>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Stops the worker of a module and forgets it.</summary>
    Task Remove(string id, CancellationToken cancellation = default);

    /// <summary>Ends what cannot outlive the portal, which is stopping.</summary>
    Task Shutdown(CancellationToken cancellation = default);
}
