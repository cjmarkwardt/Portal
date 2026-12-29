namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A job, run or build the worker holds, as it is kept across restarts. Exactly one of its requests is set.
/// </summary>
internal sealed record JobRecord
{
    /// <summary>The place in the queue.</summary>
    public long Order { get; set; }

    /// <summary>AI work.</summary>
    public StartJob? Work { get; set; }

    /// <summary>A custom action.</summary>
    public RunScript? Script { get; init; }

    /// <summary>A release build.</summary>
    public BuildRelease? Build { get; init; }

    /// <summary>Whether it has begun.</summary>
    public bool IsStarted { get; set; }

    /// <summary>Whether the AI's conversation holds its prompt.</summary>
    public bool IsPrompted { get; set; }

    /// <summary>The job.</summary>
    public string Id => Work?.JobId ?? Script?.JobId ?? Build!.JobId;

    /// <summary>The suite.</summary>
    public SuiteRef Suite => Work?.Suite ?? Script?.Suite ?? Build!.Suite;

    /// <summary>What must not be worked on by two at once.</summary>
    public string Key => Work is { Kind: not JobKind.Title } work ? $"{work.Suite.Id}/{work.ChangeId}" : Id;

    /// <summary>Whether it runs a local model.</summary>
    /// <summary>What goes first when work waits: the lower. Merges, releases and actions are first.</summary>
    public int Priority => Work?.Priority ?? 0;

    /// <summary>Whether it only names a change, which waits for nothing but its own like.</summary>
    public bool IsSmall => Work?.Kind == JobKind.Title;

    public bool IsLocalModel => (Work?.Engine ?? Build?.Engine)?.Provider == ProviderKind.Local;
}
