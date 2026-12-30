namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A merge of a line into a change, waiting for the AI.
/// </summary>
internal sealed record MergeState
{
    /// <summary>Where the change was.</summary>
    public required string Head { get; init; }

    /// <summary>Where the line is.</summary>
    public required string Line { get; init; }

    /// <summary>The merged files, conflicts and all, as the commit the AI starts from.</summary>
    public required string Prepared { get; init; }

    /// <summary>The paths, in the product, that both sides altered in ways git could not put together.</summary>
    public IReadOnlyList<string> Conflicts { get; init; } = [];

    /// <summary>Those of them that are large files, whose other version is next to them with <c>.from-line</c>.</summary>
    public IReadOnlyList<string> Chosen { get; init; } = [];
}
