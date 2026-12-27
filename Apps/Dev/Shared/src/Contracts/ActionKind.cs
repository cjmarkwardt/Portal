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
    Publish,

    /// <summary>Run by people.</summary>
    Custom
}
