namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What the AI is asked to do.
/// </summary>
internal enum EngineTaskKind
{
    /// <summary>Work on a change.</summary>
    Work,

    /// <summary>Check a merge and resolve what it finds.</summary>
    Merge,

    /// <summary>Fix what the check before a release found.</summary>
    Fix,

    /// <summary>Summarize the conversation.</summary>
    Summary,

    /// <summary>Write the title and labels of a report.</summary>
    Title,

    /// <summary>Summarize the changes of a release.</summary>
    Highlights,

    /// <summary>Answers a question that belongs to no change.</summary>
    Question,

    /// <summary>Answers someone's question about Dev, with the web to look things up and nothing else.</summary>
    Help
}
