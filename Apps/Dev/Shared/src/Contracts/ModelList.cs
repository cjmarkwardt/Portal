namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Models.
/// </summary>
public sealed record ModelList
{
    /// <summary>The models.</summary>
    public IReadOnlyList<ModelOption> Models { get; init; } = [];

    /// <summary>The model each general choice comes to, as far as it is known.</summary>
    public IReadOnlyDictionary<string, string> General { get; init; } = new Dictionary<string, string>();

    /// <summary>Why they could not be read, or null.</summary>
    public string? Problem { get; init; }
}
