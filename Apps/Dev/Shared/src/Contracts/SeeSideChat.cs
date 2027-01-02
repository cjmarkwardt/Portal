namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Notes that the viewer has seen the answers of a side chat.
/// </summary>
public sealed record SeeSideChat : IRequest<Done>
{
    /// <summary>The chat.</summary>
    public required string ChatId { get; init; }
}
