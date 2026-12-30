namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A script that makes a release.
/// </summary>
public enum ReleaseStep
{
    /// <summary>The full check before a release.</summary>
    Check,

    /// <summary>Makes the release's files.</summary>
    Build,

    /// <summary>Sends the files elsewhere.</summary>
    Deploy
}
