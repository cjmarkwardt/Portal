namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Why a change is paused.
/// </summary>
public sealed record PauseInfo
{
    /// <summary>In words.</summary>
    public required string Reason { get; init; }

    /// <summary>Whether work failed.</summary>
    public bool IsFailure { get; init; } = false;

    /// <summary>When it resumes by itself.</summary>
    public DateTimeOffset? ResumeAt { get; init; }

    /// <summary>It resumes once the engine's usage is below this percent.</summary>
    public double? ResumeBelowUsage { get; init; }

    /// <summary>Whether it will resume by itself.</summary>
    public bool AutoResumes { get; init; } = false;
}
