namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Sets how the worker runs.
/// </summary>
public sealed record Configure : IRequest<Done>
{
    /// <summary>The settings.</summary>
    public required WorkerSettings Settings { get; init; }
}
