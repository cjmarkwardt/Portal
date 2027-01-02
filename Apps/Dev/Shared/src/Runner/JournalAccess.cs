namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a job may do with the journals of what it works on.
/// </summary>
public enum JournalAccess
{
    /// <summary>It has none.</summary>
    None,

    /// <summary>It may read them.</summary>
    Read,

    /// <summary>It may read and write them.</summary>
    Write,
}
