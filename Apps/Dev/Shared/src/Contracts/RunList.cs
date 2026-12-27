namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Runs.
/// </summary>
public sealed record RunList
{
    /// <summary>Newest first.</summary>
    public IReadOnlyList<RunInfo> Runs { get; init; } = [];
}
