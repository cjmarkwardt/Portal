namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The planner of a mission.
/// </summary>
public sealed record PlannerView
{
    /// <summary>What was said, oldest first.</summary>
    public IReadOnlyList<SideChatMessage> Messages { get; init; } = [];

    /// <summary>Whether it is answering.</summary>
    public bool IsAnswering { get; init; } = false;

    /// <summary>What goes on with the answer.</summary>
    public string? Activity { get; init; }

    /// <summary>Why the last message was not answered, which can be asked again.</summary>
    public string? Problem { get; init; }

    /// <summary>Whether the last message is answered by itself once something can.</summary>
    public bool IsWaiting { get; init; } = false;
}
