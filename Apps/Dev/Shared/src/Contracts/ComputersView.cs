namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The viewer's computers.
/// </summary>
public sealed record ComputersView
{
    /// <summary>The computers.</summary>
    public IReadOnlyList<Computer> Computers { get; init; } = [];

    /// <summary>The runner for each platform.</summary>
    public IReadOnlyList<RunnerDownload> Downloads { get; init; } = [];
}
