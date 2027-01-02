namespace Markwardt.Portal.Dev.Shared;

/// <summary>How a task handed to a helper stands.</summary>
public enum HelperState
{
    /// <summary>The helper is at it.</summary>
    Working,

    /// <summary>It ended and gave its answer.</summary>
    Done,

    /// <summary>It gave no answer.</summary>
    Failed,

    /// <summary>It was stopped, by itself or with the work.</summary>
    Stopped
}
