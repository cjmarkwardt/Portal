namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Shows one's side chat to everyone who may run AI work on its change, for good.
/// </summary>
public sealed record ShareSideChat : IRequest<Done>
{
    /// <summary>The chat.</summary>
    public required string ChatId { get; init; }
}
