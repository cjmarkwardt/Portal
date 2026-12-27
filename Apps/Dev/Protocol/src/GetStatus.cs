namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What the worker is doing.
/// </summary>
public sealed record GetStatus : IRequest<WorkerStatus>;
