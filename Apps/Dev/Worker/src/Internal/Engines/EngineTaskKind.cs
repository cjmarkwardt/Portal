namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What the AI is asked to do.
/// </summary>
internal enum EngineTaskKind
{
    /// <summary>Work on a change.</summary>
    Work,

    /// <summary>Answers a question that belongs to no change.</summary>
    Question,

    /// <summary>Answers someone's question about Dev, with the web to look things up and nothing else.</summary>
    Help,

    /// <summary>Answers questions about a change, whose files it reads and cannot alter.</summary>
    Chat
}
