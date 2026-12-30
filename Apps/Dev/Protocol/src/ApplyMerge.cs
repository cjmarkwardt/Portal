namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Finishes a prepared merge with the files a runner altered and moves the line to the result. Nothing lands when
/// conflicts are left, or the line has moved.
/// </summary>
public sealed record ApplyMerge : IRequest<MergeOutcome>
{
    /// <summary>What was altered, as of work done away from the server.</summary>
    public required ApplyWork Work { get; init; }
}

/// <summary>
/// How a merge ended.
/// </summary>
public sealed record MergeOutcome
{
    /// <summary>The line's new commit, when it landed.</summary>
    public string? Commit { get; init; }

    /// <summary>Whether the change differs from its line as it was.</summary>
    public bool HasChanges { get; init; }

    /// <summary>Why it did not land, or null when it did.</summary>
    public string? Problem { get; init; }

    /// <summary>What was altered in the merged files after they were prepared.</summary>
    public IReadOnlyList<ChangedFile> Altered { get; init; } = [];
}
