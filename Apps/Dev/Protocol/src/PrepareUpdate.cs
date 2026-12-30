namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Begins an update that is carried out away from the server: the line's newest state is merged into the change's copy,
/// with what conflicts marked, and kept as a commit whoever does the work starts from.
/// </summary>
public sealed record PrepareUpdate : IRequest<PreparedUpdate>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The product, with the change's line.</summary>
    public required ProductSource Product { get; init; }

    /// <summary>What was asked of the update.</summary>
    public required string Prompt { get; init; }

    /// <summary>The change's title.</summary>
    public required string Title { get; init; }

    /// <summary>Whether it is for a merge of the change into its line rather than an update of the change.</summary>
    public bool IsMerge { get; init; }

    /// <summary>Whether the merge may end with the AI rejecting the change.</summary>
    public bool MayReject { get; init; }

    /// <summary>Who has a part in it.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];
}

/// <summary>
/// An update ready to be carried out.
/// </summary>
public sealed record PreparedUpdate
{
    /// <summary>The merged files, conflicts and all.</summary>
    public required string Commit { get; init; }

    /// <summary>What the AI is to be told.</summary>
    public required string Prompt { get; init; }
}
