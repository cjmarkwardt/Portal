namespace Markwardt.Portal;

/// <summary>
/// What an app is doing.
/// </summary>
internal enum AppState
{
    /// <summary>It is not running.</summary>
    Stopped,

    /// <summary>Its process runs.</summary>
    Running,

    /// <summary>It ended and is about to be started again.</summary>
    Restarting,

    /// <summary>It could not be run.</summary>
    Failed,
}
