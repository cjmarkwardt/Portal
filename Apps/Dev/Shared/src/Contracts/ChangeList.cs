namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Changes.
/// </summary>
public sealed record ChangeList
{
    /// <summary>Newest first.</summary>
    public IReadOnlyList<ChangeSummary> Changes { get; init; } = [];

    /// <summary>How many there are in each group asked for, given or not.</summary>
    public IReadOnlyList<int> Counts { get; init; } = [];
}
