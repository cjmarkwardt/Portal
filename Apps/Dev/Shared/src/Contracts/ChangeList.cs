namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Changes.
/// </summary>
public sealed record ChangeList
{
    /// <summary>Newest first.</summary>
    public IReadOnlyList<ChangeSummary> Changes { get; init; } = [];
}
