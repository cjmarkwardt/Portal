namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What a clone or fetch of a product's repository is given: only these refs, under these names. Posted to
/// <see cref="WorkerEnvironment.GitRefs" /> as JSON, and ahead of git's own request to
/// <see cref="WorkerEnvironment.GitUpload" />.
/// </summary>
public sealed record GitView
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The name of the branch a clone checks out, without <c>refs/heads/</c>.</summary>
    public required string Head { get; init; }

    /// <summary>The refs.</summary>
    public IReadOnlyList<GitRef> Refs { get; init; } = [];

    /// <summary>Whether git's request that follows is compressed with gzip.</summary>
    public bool IsCompressed { get; init; } = false;
}
