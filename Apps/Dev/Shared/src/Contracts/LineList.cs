namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Lines.
/// </summary>
public sealed record LineList
{
    /// <summary>The lines.</summary>
    public IReadOnlyList<LineSummary> Lines { get; init; } = [];
}
