namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Unregisters one of the viewer's runners, taking its engines out of every suite.
/// </summary>
public sealed record RemoveRunner : IRequest<Done>
{
    /// <summary>The registration.</summary>
    public required string RunnerId { get; init; }
}
