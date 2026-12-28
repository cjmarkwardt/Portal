namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Work for a runner.
/// </summary>
public sealed record RunnerJobs
{
    /// <summary>New jobs.</summary>
    public IReadOnlyList<RunnerJob> Jobs { get; init; } = [];

    /// <summary>What Dev wants to know of this computer's providers.</summary>
    public IReadOnlyList<ModelQuery> ModelQueries { get; init; } = [];

    /// <summary>The runner version Dev offers, which the runner updates itself to.</summary>
    public required string Version { get; init; }

    /// <summary>Where to download it.</summary>
    public required string DownloadUrl { get; init; }
}
