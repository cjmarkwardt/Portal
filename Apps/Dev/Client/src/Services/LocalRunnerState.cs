namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What is known of a runner on this computer.
/// </summary>
internal sealed record LocalRunnerState
{
    /// <summary>Gets what the computer runs: linux, windows or other, where there is no runner to ask.</summary>
    public required string Platform { get; init; }

    /// <summary>Gets how the runner is, or nothing when none answers.</summary>
    public LocalStatus? Status { get; init; }

    /// <summary>Gets a value indicating whether the browser does not let the page ask.</summary>
    public bool IsBlocked { get; init; }
}
