namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Returns when something the viewer watches changed after a version, or after a while.
/// </summary>
public sealed record WaitChanges : IRequest<WaitResult>
{
    /// <summary>The version already seen.</summary>
    public long After { get; init; } = 0;

    /// <summary>What is watched, or nothing for the list of suites and everything in them.</summary>
    public IReadOnlyList<Watched> Watched { get; init; } = [];
}
