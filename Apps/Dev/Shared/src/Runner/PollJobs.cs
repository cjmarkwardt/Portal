namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Waits for work, saying how the computer is.
/// </summary>
public sealed record PollJobs : IRequest<RunnerJobs>
{
    /// <summary>Whether local engines can run.</summary>
    public bool IsIsolationReady { get; init; } = false;

    /// <summary>What is missing for that.</summary>
    public string? IsolationProblem { get; init; }

    /// <summary>The runner's version.</summary>
    public required string Version { get; init; }

    /// <summary>The jobs it is running.</summary>
    public IReadOnlyList<string> ActiveJobIds { get; init; } = [];

    /// <summary>What the computer calls itself to the pages on it.</summary>
    public string MachineId { get; init; } = string.Empty;
}
