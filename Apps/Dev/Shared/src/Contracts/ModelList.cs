namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Models.
/// </summary>
public sealed record ModelList
{
    /// <summary>The models.</summary>
    public IReadOnlyList<ModelOption> Models { get; init; } = [];
}
