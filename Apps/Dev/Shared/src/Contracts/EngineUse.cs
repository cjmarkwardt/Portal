namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// How much of an engine is used and what it is limited to.
/// </summary>
public sealed record EngineUse
{
    /// <summary>The subscription windows and token budget in use.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>The share of a subscription window that may be used, or null for no limit.</summary>
    public double? LimitPercent { get; init; }

    /// <summary>The tokens that may be used in a period, or null for no limit.</summary>
    public long? LimitTokens { get; init; }

    /// <summary>The hours the token limit counts over.</summary>
    public int LimitPeriodHours { get; init; }
}
