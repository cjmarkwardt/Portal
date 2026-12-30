namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Where the deploy of a release is.
/// </summary>
public enum DeployState
{
    /// <summary>There is nothing to deploy.</summary>
    None,

    /// <summary>The script is being read.</summary>
    Reading,

    /// <summary>The script waits to be approved.</summary>
    Held,

    /// <summary>It waits for a runner.</summary>
    Waiting,

    /// <summary>It runs.</summary>
    Running,

    /// <summary>The AI is fixing what failed.</summary>
    Fixing,

    /// <summary>The fix is being recorded on the line.</summary>
    Landing,

    /// <summary>Deployed.</summary>
    Done,

    /// <summary>It failed, and the release is not deployed.</summary>
    Failed
}
