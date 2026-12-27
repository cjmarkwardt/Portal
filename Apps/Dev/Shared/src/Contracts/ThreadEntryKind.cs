namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What an entry of a change's AI thread is.
/// </summary>
public enum ThreadEntryKind
{
    /// <summary>Something sent to the AI.</summary>
    Prompt,

    /// <summary>A status update.</summary>
    Status,

    /// <summary>A final summary.</summary>
    Summary,

    /// <summary>A note from Dev, such as a pause or failure.</summary>
    Note
}
