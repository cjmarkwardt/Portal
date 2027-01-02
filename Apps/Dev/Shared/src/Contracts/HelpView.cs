namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A help chat.
/// </summary>
public sealed record HelpView
{
    /// <summary>Whether the viewer can ask: they are a developer or up and the suite has a default engine.</summary>
    public bool IsAvailable { get; init; }

    /// <summary>Whether a question is being answered.</summary>
    public bool IsAnswering { get; init; }

    /// <summary>What that question waits for, or null when it is being worked on.</summary>
    public string? Activity { get; init; }

    /// <summary>What was asked and answered, oldest first.</summary>
    public IReadOnlyList<HelpMessage> Messages { get; init; } = [];

    /// <summary>Why the last question was not answered.</summary>
    public string? Problem { get; init; }
}
