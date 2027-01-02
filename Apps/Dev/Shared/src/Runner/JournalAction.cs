namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What an AI asks of journals.
/// </summary>
public enum JournalAction
{
    /// <summary>The texts of the notes of a journal, or of all it has.</summary>
    Read,

    /// <summary>A note with its details.</summary>
    Open,

    /// <summary>Adding a note, or editing the one that is named.</summary>
    Write,

    /// <summary>Removing a note.</summary>
    Remove,
}
