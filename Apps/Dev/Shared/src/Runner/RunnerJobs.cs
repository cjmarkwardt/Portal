namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Work for a runner.
/// </summary>
public sealed record RunnerJobs
{
    /// <summary>New jobs.</summary>
    public IReadOnlyList<RunnerJob> Jobs { get; init; } = [];

    /// <summary>What Dev wants to know of this computer's providers.</summary>
    public IReadOnlyList<RunnerQuery> Queries { get; init; } = [];

    /// <summary>The runner version Dev offers, which the runner updates itself to.</summary>
    public required string Version { get; init; }

    /// <summary>The address Dev is at now, which the runner moves to when it is another than it asked, or null to say nothing of it.</summary>
    public string? Url { get; init; }

    /// <summary>Where to download it.</summary>
    public required string DownloadUrl { get; init; }

    /// <summary>Whether the account unregistered this runner, which then forgets its engines, keys and sign-ins.</summary>
    public bool IsUnregistered { get; init; } = false;

    /// <summary>How many local engines the registration has, which is whether it needs a virtual machine.</summary>
    public int Engines { get; init; } = 0;

    /// <summary>The engines and image engines the account has on the runner.</summary>
    public IReadOnlyList<RunnerAccount> Accounts { get; init; } = [];
}
