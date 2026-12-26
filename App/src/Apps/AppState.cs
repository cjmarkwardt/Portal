namespace Markwardt.Portal;

/// <summary>
/// What an app is doing.
/// </summary>
internal enum AppState
{
    /// <summary>It is not running.</summary>
    Stopped,

    /// <summary>Its module runs.</summary>
    Running,

    /// <summary>Its module did not start.</summary>
    Failed,
}
