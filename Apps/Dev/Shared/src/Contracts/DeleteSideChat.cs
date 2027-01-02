namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Deletes one's private side chat, or a shared one.
/// </summary>
public sealed record DeleteSideChat : IRequest<Done>
{
    /// <summary>The chat.</summary>
    public required string ChatId { get; init; }
}
