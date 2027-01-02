namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Says something to a mission's planner, which answers later, alters nothing and goes by it when it next picks.
/// </summary>
public sealed record AskPlanner : IRequest<Done>
{
    /// <summary>The mission.</summary>
    public required string CycleId { get; init; }

    /// <summary>What to say, which may be empty where something is quoted.</summary>
    public required string Text { get; init; }

    /// <summary>The comments of its discussion to quote.</summary>
    public IReadOnlyList<string> QuoteIds { get; init; } = [];
}
