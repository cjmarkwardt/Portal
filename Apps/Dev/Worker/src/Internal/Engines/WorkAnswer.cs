namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What the AI answers when its work on a change has ended, which Live AI checks against this shape.
/// </summary>
[Description("How the work ended. Answer only once nothing of it is under way any more.")]
internal sealed record WorkAnswer
{
    /// <summary>Gets the end of work that is done.</summary>
    public static string Done { get; } = "done";

    /// <summary>Gets the end of work that cannot be done.</summary>
    public static string Cannot { get; } = "cannot";

    /// <summary>Gets the end of work that stopped before it was done.</summary>
    public static string Unfinished { get; } = "unfinished";

    /// <summary>Gets the end of a merge the instructions say to reject.</summary>
    public static string Rejected { get; } = "rejected";

    /// <summary>How it ended.</summary>
    [Description("done: all that was asked is done. cannot: it cannot be finished, for the reason given. unfinished: you were asked to pause and work is left. rejected: the instructions for merging say to reject this change.")]
    public required string End { get; init; }

    /// <summary>What was done.</summary>
    [Description("A short final summary of what you did, as Markdown, for the people who asked.")]
    public required string Summary { get; init; }

    /// <summary>Why it cannot, or rejects.</summary>
    [Description("Why it cannot be finished or is rejected, else null.")]
    public string? Reason { get; init; }

    /// <summary>The change's title.</summary>
    [Description("The title of the change, only when the instructions ask for one, else null.")]
    public string? Title { get; init; }

    /// <summary>The change's labels.</summary>
    [Description("The labels of the change, only when the instructions ask for them, else null.")]
    public IReadOnlyList<string>? Labels { get; init; }

    /// <summary>The line the change belongs on.</summary>
    [Description("The kind of line the change belongs on, only when the instructions ask for it and it is another than its own, else null.")]
    public string? Line { get; init; }
}
