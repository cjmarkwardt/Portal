namespace Markwardt.Portal.Dev.Shared;

/// <summary>A task the AI of a job handed to a helper, said once as it begins and once as it ends.</summary>
public sealed record HelperTask
{
    /// <summary>What tells it from the others of the job.</summary>
    public required string Id { get; init; }

    /// <summary>The helper's name in the job, or null for one on the model of the work itself.</summary>
    public string? Name { get; init; }

    /// <summary>What it was given to do.</summary>
    public string Text { get; init; } = "";

    /// <summary>How it stands.</summary>
    public required HelperState State { get; init; }

    /// <summary>Why it failed, when that is known.</summary>
    public string? Problem { get; init; }
}
