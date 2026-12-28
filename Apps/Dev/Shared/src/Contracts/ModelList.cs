namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Models.
/// </summary>
public sealed record ModelList
{
    /// <summary>The models.</summary>
    public IReadOnlyList<ModelOption> Models { get; init; } = [];

    /// <summary>Why they could not be read, or null.</summary>
    public string? Problem { get; init; }
}
