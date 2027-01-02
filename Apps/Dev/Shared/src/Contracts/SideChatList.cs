namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The side chats of a change or a line.
/// </summary>
public sealed record SideChatList
{
    /// <summary>The chats, the last one used first.</summary>
    public IReadOnlyList<SideChatSummary> Chats { get; init; } = [];

    /// <summary>For a line's, the agents the viewer may ask.</summary>
    public IReadOnlyList<AgentChoice> Agents { get; init; } = [];

    /// <summary>For a line's, the agents asked when none is chosen, in groups that take turns and fall back.</summary>
    public IReadOnlyList<IReadOnlyList<string>> DefaultAgentIds { get; init; } = [];
}
