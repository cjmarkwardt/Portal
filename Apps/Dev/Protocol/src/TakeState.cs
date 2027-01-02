namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Gives a runner's worker a state fetched from Dev. Posted to <see cref="WorkerEnvironment.State" /> as the length of
/// this as JSON in four bytes, most significant first, that JSON, then the pack.
/// </summary>
public sealed record TakeState
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The commit, which comes without those before it.</summary>
    public required string Commit { get; init; }
}
