namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks the AI about a change or a line, which is answered later and alters nothing.
/// </summary>
public sealed record AskSideChat : IRequest<IdResult>
{
    /// <summary>The change, or null for a line.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The line, where no change is given.</summary>
    public string? LineId { get; init; }

    /// <summary>The chat, or null to start one.</summary>
    public string? ChatId { get; init; }

    /// <summary>The question.</summary>
    public required string Text { get; init; }

    /// <summary>The agent to answer from now on, or null to leave it as it is, which at first is the default.</summary>
    public string? AgentId { get; init; }
}
