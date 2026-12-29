namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What an import left out.
/// </summary>
public sealed record ImportResult
{
    /// <summary>The paths of the submodules, which are not imported.</summary>
    public IReadOnlyList<string> Submodules { get; init; } = [];
}
