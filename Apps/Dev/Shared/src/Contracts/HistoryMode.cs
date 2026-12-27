namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a lines table cell says about a change.
/// </summary>
public enum HistoryMode
{
    /// <summary>Not on the line.</summary>
    Absent,

    /// <summary>On the line but not merged.</summary>
    Pending,

    /// <summary>Merged on the line.</summary>
    Merged,

    /// <summary>Released on the line.</summary>
    Released
}
