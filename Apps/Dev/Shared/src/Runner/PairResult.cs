namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A signed-in runner.
/// </summary>
public sealed record PairResult
{
    /// <summary>The bearer token to send from now on.</summary>
    public required string Token { get; init; }

    /// <summary>The computer's identifier.</summary>
    public required string ComputerId { get; init; }
}
