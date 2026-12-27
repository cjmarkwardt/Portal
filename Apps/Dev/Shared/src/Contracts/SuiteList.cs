namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Suites.
/// </summary>
public sealed record SuiteList
{
    /// <summary>The suites.</summary>
    public IReadOnlyList<SuiteSummary> Suites { get; init; } = [];
}
