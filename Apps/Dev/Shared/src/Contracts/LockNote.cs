namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Locks a note against agents, or unlocks it.
/// </summary>
public sealed record LockNote : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The note.</summary>
    public required string NoteId { get; init; }

    /// <summary>Whether it is locked.</summary>
    public required bool IsLocked { get; init; }
}
