namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Applies the work of a local engine to a change's copy and commits it.
/// </summary>
public sealed record ApplyWork : IRequest<CheckpointResult>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The product edited.</summary>
    public required ProductSource Product { get; init; }

    /// <summary>A folder on the server with the added and altered files, by their paths.</summary>
    public required string Folder { get; init; }

    /// <summary>The added and altered files.</summary>
    public IReadOnlyList<SourceFile> Changed { get; init; } = [];

    /// <summary>The deleted files.</summary>
    public IReadOnlyList<string> Deleted { get; init; } = [];

    /// <summary>The change's title.</summary>
    public required string Title { get; init; }

    /// <summary>Who is credited.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];
}
