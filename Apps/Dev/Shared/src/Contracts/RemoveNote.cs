namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a note from its journal.
/// </summary>
public sealed record RemoveNote : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The note.</summary>
    public required string NoteId { get; init; }
}
