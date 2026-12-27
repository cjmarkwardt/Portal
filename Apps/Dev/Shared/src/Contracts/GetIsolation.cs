namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Checks the server's isolation.
/// </summary>
public sealed record GetIsolation : IRequest<IsolationSetup>;
