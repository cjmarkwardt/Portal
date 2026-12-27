namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a job asks the runner to do.
/// </summary>
public enum RunnerJobKind
{
    /// <summary>Run a local action.</summary>
    Action,

    /// <summary>Run AI work with a local engine.</summary>
    Work,

    /// <summary>Pause work under way softly.</summary>
    Pause,

    /// <summary>Cut work under way off.</summary>
    Stop,

    /// <summary>Join a prompt to work under way.</summary>
    Send,

    /// <summary>Cancel a run.</summary>
    Cancel
}
