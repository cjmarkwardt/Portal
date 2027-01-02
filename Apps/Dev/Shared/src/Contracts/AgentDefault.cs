namespace Markwardt.Portal.Dev.Shared;

/// <summary>The agents set for a use.</summary>
public sealed record AgentDefault
{
    /// <summary>The use.</summary>
    public required DefaultUse Use { get; init; }

    /// <summary>The agents, in groups that take turns and fall back.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Groups { get; init; } = [];
}
