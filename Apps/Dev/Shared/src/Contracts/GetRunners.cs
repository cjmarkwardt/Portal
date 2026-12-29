namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The viewer's registered runners, with their local engines.
/// </summary>
public sealed record GetRunners : IRequest<RunnersView>;
