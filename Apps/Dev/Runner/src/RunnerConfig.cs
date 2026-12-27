namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The sign-in of a runner.
/// </summary>
internal sealed record RunnerConfig
{
    /// <summary>Gets the address of Dev.</summary>
    public required string Url { get; init; }

    /// <summary>Gets the token.</summary>
    public required string Token { get; init; }

    /// <summary>Gets the computer's identifier in Dev.</summary>
    public required string ComputerId { get; init; }
}
