namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What happened to a job.
/// </summary>
public enum WorkerEventKind
{
    /// <summary>It waits for a slot; Number is its place.</summary>
    Queued,

    /// <summary>It began.</summary>
    Started,

    /// <summary>A status update of the AI, in Text.</summary>
    Status,

    /// <summary>More output of a script, in Text.</summary>
    Output,

    /// <summary>It ended well. Text is the final summary, title or conversation summary. Commit is the checkpoint or, for a merge, the merged commit. HasChanges says whether files differ.</summary>
    Completed,

    /// <summary>It stopped because it was asked to pause.</summary>
    Paused,

    /// <summary>It failed; Text says why. For a merge nothing has landed.</summary>
    Failed,

    /// <summary>The engine's provider limit was reached; ResetsAt says when there is room.</summary>
    LimitReached,

    /// <summary>Tokens used and usage windows of the engine.</summary>
    Usage,

    /// <summary>A script run ended; Success says how, Files what it handed back.</summary>
    Finished,

    /// <summary>A script run went on to its next step, named by the text.</summary>
    Step,

    /// <summary>The AI wants an image made, to be answered with <see cref="AnswerImage" />.</summary>
    Image,

    /// <summary>The AI reads or writes journals, to be answered with <see cref="AnswerJournal" />.</summary>
    Journal,

    /// <summary>The AI handed a task to a helper, or one ended.</summary>
    Helper
}
