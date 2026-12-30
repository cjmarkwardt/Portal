namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What an action is for.
/// </summary>
public enum ActionKind
{
    /// <summary>Prepares isolated environments.</summary>
    Setup,

    /// <summary>The full check before a release.</summary>
    Check,

    /// <summary>Makes a release's files.</summary>
    Build,

    /// <summary>Sends a release's files elsewhere.</summary>
    Deploy,

    /// <summary>Run by people.</summary>
    Custom
}
