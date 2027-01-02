namespace Markwardt.Portal.Dev.Tests;

/// <summary>The engine and settings a job was given.</summary>
internal sealed record RigEngine(string EngineId, string? Model, string? Effort);

/// <summary>A job the rig's runner took: what Dev keeps of it, and what the runner was handed.</summary>
internal sealed record RigJob
{
    public required string JobId { get; init; }

    public required JobKind Kind { get; init; }

    public required string ChangeId { get; init; }

    public string? ReleaseId { get; init; }

    /// <summary>The mission whose planner it is for.</summary>
    public string? CycleId { get; init; }

    /// <summary>The side chat or planner it answers in.</summary>
    public string? ChatId { get; init; }

    public required string Prompt { get; init; }

    public required string Instructions { get; init; }

    public required RigEngine Engine { get; init; }

    public bool Continue { get; init; }

    public bool MayReject { get; init; }

    public string? History { get; init; }

    public string? Missed { get; init; }

    public string? Record { get; init; }

    public required RunnerJob Handed { get; init; }
}
