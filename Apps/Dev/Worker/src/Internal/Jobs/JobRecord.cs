namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A job or script run the worker holds, as it is kept across restarts. Exactly one of its requests is set.
/// </summary>
internal sealed record JobRecord
{
    /// <summary>The place in the queue.</summary>
    public long Order { get; set; }

    /// <summary>AI work.</summary>
    public StartJob? Work { get; set; }

    /// <summary>A script of a release.</summary>
    public RunScript? Script { get; init; }

    /// <summary>Whether it has begun.</summary>
    public bool IsStarted { get; set; }

    /// <summary>Whether the AI's conversation holds its prompt.</summary>
    public bool IsPrompted { get; set; }

    /// <summary>The job.</summary>
    public string Id => Work?.JobId ?? Script!.JobId;

    /// <summary>The suite.</summary>
    public SuiteRef Suite => Work?.Suite ?? Script!.Suite;

    /// <summary>What must not be worked on by two at once.</summary>
    public string Key => Work is { } work ? $"{work.Suite.Key}/{work.ChangeId}" : Id;

    /// <summary>What goes first when work waits: the lower. Merges and release scripts are first.</summary>
    public int Priority => Work?.Priority ?? 0;
}
