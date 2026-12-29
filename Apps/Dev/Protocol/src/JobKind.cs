namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What a job of the worker is.
/// </summary>
public enum JobKind
{
    /// <summary>AI work on a change.</summary>
    Work,

    /// <summary>Merge a change into its line, with the AI checking and resolving.</summary>
    Merge,

    /// <summary>Summarize a change's conversation, altering nothing.</summary>
    Summary,

    /// <summary>Write a short title for a report, altering nothing.</summary>
    Title,

    /// <summary>Merge a change's line into it, with the AI resolving, leaving the line as it is.</summary>
    Update
}
