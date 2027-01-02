namespace Markwardt.Portal.Dev.Client;

/// <summary>What side chats are about and what can be done in them.</summary>
public sealed record ChatPlace
{
    /// <summary>The change, or null for a line's.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The line, or null for a change's.</summary>
    public string? LineId { get; init; }

    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The address of its page.</summary>
    public required string Address { get; init; }

    /// <summary>The product typed about, when the viewer may dictate on it.</summary>
    public string? DictateFor { get; init; }

    /// <summary>The agents to choose among.</summary>
    public IReadOnlyList<AgentChoice> Agents { get; init; } = [];

    /// <summary>What answers when none is chosen, or null where one has to be.</summary>
    public string? Usual { get; init; }

    /// <summary>Whether anything can be asked now.</summary>
    public bool CanAsk { get; init; } = true;

    /// <summary>What picking out an answer does, or null where none can be.</summary>
    public string? Pick { get; init; }

    /// <summary>Gets what it is called.</summary>
    public string Noun => LineId is null ? "change" : "line";

    /// <summary>Gets the identifier of what it is about.</summary>
    public string Id => ChangeId ?? LineId ?? string.Empty;
}
