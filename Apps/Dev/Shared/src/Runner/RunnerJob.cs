namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// One job.
/// </summary>
public sealed record RunnerJob
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>What to do.</summary>
    public required RunnerJobKind Kind { get; init; }

    /// <summary>The job a pause, stop, send or cancel is about.</summary>
    public string? TargetJobId { get; init; }

    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The folder of the product in the copy.</summary>
    public required string ProductFolder { get; init; }

    /// <summary>For a local action on a change, the change.</summary>
    public string? ChangeId { get; init; }

    /// <summary>For a local action on a change, when the checkpoint it runs was made.</summary>
    public DateTimeOffset? CheckpointTime { get; init; }

    /// <summary>The version of a release.</summary>
    public string? Version { get; init; }

    /// <summary>Which local copy to use; the same key reuses the copy. Empty for a question about a line.</summary>
    public required string CopyKey { get; init; }

    /// <summary>The folders of the products whose files the copy holds, the first being the one worked on.</summary>
    public IReadOnlyList<string> Folders { get; init; } = [];

    /// <summary>The script to run.</summary>
    public string? Script { get; init; }

    /// <summary>Which script of a release this is.</summary>
    public ReleaseStep? Step { get; init; }

    /// <summary>The content of a Deploy script, which is all of the product's files that run gets.</summary>
    public string? ScriptContent { get; init; }

    /// <summary>For a script of a release, the change its files are of when they are not on the line yet.</summary>
    public string? UnmergedId { get; init; }

    /// <summary>Variables for the script.</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /// <summary>The prompt for AI work.</summary>
    public string? Prompt { get; init; }

    /// <summary>The instructions for AI work.</summary>
    public string? Instructions { get; init; }

    /// <summary>claude, codex, copilot or local.</summary>
    public string? Provider { get; init; }

    /// <summary>The local engine the job is for.</summary>
    public string? EngineId { get; init; }

    /// <summary>The sign-in the job is for.</summary>
    public string? SignInId { get; init; }

    /// <summary>The address of a proxy or router that requests go to instead of the provider.</summary>
    public string? Address { get; init; }

    /// <summary>The identifiers of the account's linked services the AI may use, given only with work of the engine's owner.</summary>
    public IReadOnlyList<string> Connectors { get; init; } = [];

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>Whether that server takes one prompt at a time.</summary>
    public bool IsOnePromptAtATime { get; init; } = true;

    /// <summary>How many tokens of a conversation its models take, or null for what the server says.</summary>
    public int? ContextTokens { get; init; }

    /// <summary>The model.</summary>
    public string? Model { get; init; }

    /// <summary>The effort.</summary>
    public string? Effort { get; init; }

    /// <summary>The helpers its AI may hand tasks to by name.</summary>
    public IReadOnlyList<JobHelper> Helpers { get; init; } = [];

    /// <summary>Whether its AI may also hand tasks to helpers on its own model.</summary>
    public bool HelpsItself { get; init; } = false;

    /// <summary>Which conversation to continue.</summary>
    public string? SessionKey { get; init; }

    /// <summary>A summary of the earlier conversation, when there is no session yet.</summary>
    public string? History { get; init; }

    /// <summary>What goes first when work waits: the lower.</summary>
    public int Priority { get; init; }

    /// <summary>Whether a local action starts in a folder without anything built before.</summary>
    public bool IsClean { get; init; } = false;

    /// <summary>The port Dev answers on directly on its own computer, for a runner there to fetch files from.</summary>
    public int? DirectPort { get; init; }

    /// <summary>The host Dev is asked for on that port.</summary>
    public string? DirectHost { get; init; }

    /// <summary>For what is dropped: whether the AI's conversation is kept, since the change may be taken up again.</summary>
    public bool IsKeptForLater { get; init; } = false;

    /// <summary>What was said since the engine's conversation last saw the change.</summary>
    public string? Missed { get; init; }

    /// <summary>The whole history of the change, given as a file.</summary>
    public string? Record { get; init; }

    /// <summary>The line of the change.</summary>
    public string? LineId { get; init; }

    /// <summary>For a drop, that the change was merged, so it is what the next of its line is cloned from.</summary>
    public bool IsMerged { get; init; } = false;

    /// <summary>
    /// For a prompt sent to work under way, the files attached to it; for a script of a release, the release files it is
    /// given, named by their paths in its folder.
    /// </summary>
    public IReadOnlyList<RunnerAttachment> Attachments { get; init; } = [];

    /// <summary>What the work may do with images, or null for nothing.</summary>
    public ImageOffer? Images { get; init; }

    /// <summary>About how many minutes lie between the reports of the AI while it works, 0 for none.</summary>
    public int StatusMinutes { get; init; }

    /// <summary>Whether the AI first says what it understood of a prompt.</summary>
    public bool ConfirmsPrompts { get; init; } = false;

    /// <summary>What its AI may do with the journals of what it works on.</summary>
    public JournalAccess Journals { get; init; }

    /// <summary>For a question about files, whether its conversation is for it alone and forgotten once it is answered.</summary>
    public bool IsOnce { get; init; } = false;

    /// <summary>For a question, whether it may use the web.</summary>
    public bool AllowsWeb { get; init; } = false;

    /// <summary>For a question, the shape of its answer, or null for plain text.</summary>
    public AnswerShape? Shape { get; init; }

    /// <summary>What work is to say of itself when it ends.</summary>
    public WorkAsks Asks { get; init; } = new();
}
