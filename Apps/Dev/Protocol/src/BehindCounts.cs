namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// How far changes are behind their line.
/// </summary>
public sealed record BehindCounts
{
    /// <summary>The count of each change; one that has no copy yet is left out.</summary>
    public IReadOnlyDictionary<string, int> Changes { get; init; } = new Dictionary<string, int>();
}
