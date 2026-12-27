namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Carries out one kind of job.
/// </summary>
internal interface IJobRunner
{
    /// <summary>Carries the job out.</summary>
    /// <param name="context">The job.</param>
    /// <param name="cancellation">Stops it at once.</param>
    /// <returns>The event that says how it ended.</returns>
    Task<WorkerEvent> Run(IJobContext context, CancellationToken cancellation = default);
}
