namespace Markwardt.Portal.Dev;

/// <summary>What is being done to make a release.</summary>
internal enum ReleaseStage
{
    /// <summary>Build.</summary>
    Building,

    /// <summary>The AI writes the summary of its changes.</summary>
    Summarizing,

    /// <summary>The AI fixes what failed.</summary>
    Fixing,

    /// <summary>Check.</summary>
    Checking,

    /// <summary>The actions of what it is made from are read.</summary>
    Reading,

    /// <summary>What the AI fixed is recorded on the line.</summary>
    Landing,
}
