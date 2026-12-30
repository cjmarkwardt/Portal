namespace Markwardt.Portal.Dev;

/// <summary>What is being done to make a release.</summary>
internal enum ReleaseStage
{
    /// <summary>The server checks and publishes it.</summary>
    Building,

    /// <summary>The AI writes its summary.</summary>
    Summarizing,

    /// <summary>The AI fixes what the check found.</summary>
    Fixing,
}
