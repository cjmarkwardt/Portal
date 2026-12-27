namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Usage windows.
/// </summary>
public sealed record EngineUsage
{
    /// <summary>The windows, none when the provider reports none.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];
}
