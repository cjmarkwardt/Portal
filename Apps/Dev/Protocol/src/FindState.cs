namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks a runner's worker what it has of a state of a product, and what it has that fetching it can build on.
/// </summary>
public sealed record FindState : IRequest<StateFound>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The commit.</summary>
    public required string Commit { get; init; }
}

/// <summary>
/// What there is of a state.
/// </summary>
public sealed record StateFound
{
    /// <summary>Whether the commit is there with all its files but those kept by pointer.</summary>
    public bool IsPresent { get; init; } = false;

    /// <summary>The commits there are, when it is not.</summary>
    public IReadOnlyList<string> Commits { get; init; } = [];

    /// <summary>The contents it names that are not there, when it is present.</summary>
    public IReadOnlyList<LfsPart> Missing { get; init; } = [];
}

/// <summary>
/// A content that is not there, or not all of it.
/// </summary>
public sealed record LfsPart
{
    /// <summary>The content.</summary>
    public required LfsFile Content { get; init; }

    /// <summary>The bytes there are of it from a transfer that was cut off.</summary>
    public long Received { get; init; }
}
