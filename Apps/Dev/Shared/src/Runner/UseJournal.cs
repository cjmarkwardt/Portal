namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reads or writes the journals a job has, for its AI.
/// </summary>
public sealed record UseJournal : IRequest<JournalAnswer>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>What to do.</summary>
    public required JournalCall Call { get; init; }
}

/// <summary>
/// What the AI is told.
/// </summary>
public sealed record JournalAnswer
{
    /// <summary>What was read, or that it is done.</summary>
    public string Text { get; init; } = "";

    /// <summary>Why it was not done.</summary>
    public string? Problem { get; init; }
}
