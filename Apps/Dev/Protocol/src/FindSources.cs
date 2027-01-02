namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Finds the commits of states.
/// </summary>
public sealed record FindSources : IRequest<SourcesFound>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The states.</summary>
    public IReadOnlyList<TreeSource> Sources { get; init; } = [];
}

/// <summary>
/// The commits, in the order the states were asked for.
/// </summary>
public sealed record SourcesFound
{
    /// <summary>The states.</summary>
    public IReadOnlyList<SourceState> Sources { get; init; } = [];
}
