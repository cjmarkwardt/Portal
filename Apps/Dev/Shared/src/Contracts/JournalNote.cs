namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A note of a journal.
/// </summary>
public sealed record JournalNote
{
    /// <summary>The identifier, unique in its suite.</summary>
    public required string Id { get; init; }

    /// <summary>What it says, on one line.</summary>
    public required string Text { get; init; }

    /// <summary>What more there is to say, empty for nothing.</summary>
    public string Details { get; init; } = "";

    /// <summary>Whether agents can neither edit nor remove it.</summary>
    public bool IsLocked { get; init; } = false;

    /// <summary>When it was last written.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Who last wrote it, or null for an agent.</summary>
    public Person? Author { get; init; }

    /// <summary>The change whose agent last wrote it, or null where none did for a change.</summary>
    public NoteOrigin? Origin { get; init; }
}
