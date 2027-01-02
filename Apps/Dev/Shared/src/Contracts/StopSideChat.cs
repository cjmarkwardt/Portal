namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gives up the question a side chat is answering.
/// </summary>
public sealed record StopSideChat : IRequest<Done>
{
    /// <summary>The chat.</summary>
    public required string ChatId { get; init; }
}
