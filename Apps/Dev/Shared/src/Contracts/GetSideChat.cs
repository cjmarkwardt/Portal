namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gets a side chat.
/// </summary>
public sealed record GetSideChat : IRequest<SideChatView>
{
    /// <summary>The chat.</summary>
    public required string ChatId { get; init; }
}
