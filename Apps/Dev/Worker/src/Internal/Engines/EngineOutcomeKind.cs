namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// How a run of the AI ended.
/// </summary>
internal enum EngineOutcomeKind
{
    /// <summary>It finished.</summary>
    Completed,

    /// <summary>It stopped because it was asked to pause.</summary>
    Paused,

    /// <summary>It failed or said it cannot finish.</summary>
    Failed,

    /// <summary>The provider's limit was reached.</summary>
    LimitReached
}
