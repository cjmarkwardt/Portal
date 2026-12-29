namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Lists the files of some states of a suite's products, without writing them anywhere.
/// </summary>
public sealed record ListSources : IRequest<SourceListing>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The states and the folder name of each.</summary>
    public IReadOnlyList<TreeSource> Sources { get; init; } = [];
}
