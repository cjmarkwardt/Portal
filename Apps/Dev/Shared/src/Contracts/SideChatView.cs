namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A side chat: questions to the AI about a change or a line that alter no file.
/// </summary>
public sealed record SideChatView
{
    /// <summary>What lists show of it.</summary>
    public required SideChatSummary Summary { get; init; }

    /// <summary>What was asked and answered, oldest first.</summary>
    public IReadOnlyList<SideChatMessage> Messages { get; init; } = [];

    /// <summary>Why the last question was not answered, which can be asked again.</summary>
    public string? Problem { get; init; }

    /// <summary>The agent it is kept on, or null for the default.</summary>
    public string? AgentId { get; init; }

    /// <summary>Whether the viewer may share it, which is for good.</summary>
    public bool CanShare { get; init; }
}
