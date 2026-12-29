namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What became of an idle change's copy.
/// </summary>
public sealed record CopyFreed
{
    /// <summary>Whether no copy of it is left.</summary>
    public required bool IsFreed { get; init; }
}
