namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Removes the copy and environment of a change that has been idle, which are made again from its checkpoints when needed.
/// A copy with edits no checkpoint holds, or with work under way, is kept.
/// </summary>
public sealed record FreeCopy : IRequest<CopyFreed>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
