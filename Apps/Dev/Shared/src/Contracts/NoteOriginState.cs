namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Where the change a note comes from stands.
/// </summary>
public enum NoteOriginState
{
    /// <summary>Its code is on no line yet.</summary>
    NotMerged,

    /// <summary>Its code is on its line.</summary>
    Merged,

    /// <summary>It was given up.</summary>
    Cancelled,
}
