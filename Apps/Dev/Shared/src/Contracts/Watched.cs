namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What an open page shows, which says what it waits for. The narrowest that is given holds; with none given it is
/// the list of suites and everything in them.
/// </summary>
public sealed record Watched
{
    /// <summary>A suite with its products, changes and releases.</summary>
    public string? SuiteId { get; init; }

    /// <summary>A product with its lines, changes and releases.</summary>
    public string? ProductId { get; init; }

    /// <summary>A change with its work.</summary>
    public string? ChangeId { get; init; }

    /// <summary>A mission with its changes and planner.</summary>
    public string? CycleId { get; init; }

    /// <summary>The change or line whose side chats are shown.</summary>
    public string? ChatsOfId { get; init; }

    /// <summary>The suite whose journals, or those of what is in it, are shown.</summary>
    public string? JournalsOfId { get; init; }

    /// <summary>A run of an action.</summary>
    public string? RunId { get; init; }

    /// <summary>The suite of the viewer's help chat.</summary>
    public string? HelpId { get; init; }

    /// <summary>Whether it is the list of suites with the viewer's own agents, engines, runners and access tokens.</summary>
    public bool IsOwn { get; init; } = false;
}
