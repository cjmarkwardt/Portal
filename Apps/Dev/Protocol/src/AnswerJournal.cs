namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Gives an AI what it asked of the journals.
/// </summary>
public sealed record AnswerJournal : IRequest<Done>
{
    /// <summary>The call, as <see cref="WorkerEvent.Journal" /> names it.</summary>
    public required string CallId { get; init; }

    /// <summary>The answer.</summary>
    public required JournalAnswer Answer { get; init; }
}
