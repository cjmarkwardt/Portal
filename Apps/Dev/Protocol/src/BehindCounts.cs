namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What changes of a line lack of it.
/// </summary>
public sealed record BehindCounts
{
    /// <summary>The merged changes each change does not have; one with no commit recorded is left out.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Changes { get; init; } = new Dictionary<string, IReadOnlyList<string>>();
}
