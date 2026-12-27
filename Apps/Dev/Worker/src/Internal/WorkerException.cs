namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Something the caller of the worker is told: what was asked cannot be done, and why.
/// </summary>
/// <param name="message">Why.</param>
internal sealed class WorkerException(string message) : Exception(message);
