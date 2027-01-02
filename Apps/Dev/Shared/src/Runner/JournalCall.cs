namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// One use of the journals by an AI.
/// </summary>
public sealed record JournalCall
{
    /// <summary>Tells it apart from every other, so that one sent again is carried out once.</summary>
    public required string Id { get; init; }

    /// <summary>What to do.</summary>
    public required JournalAction Action { get; init; }

    /// <summary>The journal, by its name: line, major, product or suite.</summary>
    public string? Journal { get; init; }

    /// <summary>The note to open, edit or remove.</summary>
    public string? NoteId { get; init; }

    /// <summary>What the note says, or null to leave it.</summary>
    public string? Text { get; init; }

    /// <summary>What more there is to say, or null to leave it.</summary>
    public string? Details { get; init; }
}
