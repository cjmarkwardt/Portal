namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Commits the work of a runner on a change's branch.
/// </summary>
public sealed record ApplyWork : IRequest<CheckpointResult>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The product edited.</summary>
    public required ProductSource Product { get; init; }

    /// <summary>The commit the runner pushed, or null when it altered nothing.</summary>
    public string? Commit { get; init; }

    /// <summary>The change's title.</summary>
    public required string Title { get; init; }

    /// <summary>Who is credited.</summary>
    public IReadOnlyList<Contributor> Credits { get; init; } = [];
}
