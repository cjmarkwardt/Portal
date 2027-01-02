namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gets the side chats of a change or a line that the viewer sees: their own and the shared ones.
/// </summary>
public sealed record GetSideChats : IRequest<SideChatList>
{
    /// <summary>The change, or null for a line.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The line, where no change is given.</summary>
    public string? LineId { get; init; }
}
