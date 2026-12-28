namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// How a command ended.
/// </summary>
internal sealed record CliResult
{
    /// <summary>Whether it exited with success.</summary>
    public required bool Success { get; init; }

    /// <summary>What it printed, errors after the rest.</summary>
    public string Output { get; init; } = string.Empty;
}
