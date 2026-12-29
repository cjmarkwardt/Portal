namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The viewer's registered runners, and how a runner is set up.
/// </summary>
public sealed record RunnersView
{
    /// <summary>The registered runners.</summary>
    public IReadOnlyList<Runner> Runners { get; init; } = [];

    /// <summary>Whether the viewer may register a runner, which only developers of some suite use.</summary>
    public bool CanRegister { get; init; } = false;

    /// <summary>The runner's program for each platform.</summary>
    public IReadOnlyList<RunnerDownload> Downloads { get; init; } = [];

    /// <summary>What installs the runner on Linux.</summary>
    public required string Command { get; init; }

    /// <summary>What installs the runner on Windows.</summary>
    public required string WindowsCommand { get; init; }

    /// <summary>The newest version of the runner, which one that is not registered learns of from a page.</summary>
    public string Version { get; init; } = string.Empty;
}
