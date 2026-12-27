namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Where a run or release build is.
/// </summary>
public enum RunState
{
    /// <summary>Waiting for a slot or a computer.</summary>
    Waiting,

    /// <summary>Running.</summary>
    Running,

    /// <summary>Finished well.</summary>
    Succeeded,

    /// <summary>Failed.</summary>
    Failed
}
