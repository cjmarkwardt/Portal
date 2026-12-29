namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Registers a runner with a code from a page on its computer. It is the one runner request sent without a token.
/// </summary>
public sealed record PairRunner : IRequest<PairResult>
{
    /// <summary>The code.</summary>
    public required string Code { get; init; }

    /// <summary>What the computer calls itself to the pages on it.</summary>
    public required string MachineId { get; init; }

    /// <summary>The computer's name.</summary>
    public required string ComputerName { get; init; }

    /// <summary>linux or windows.</summary>
    public required string Platform { get; init; }

    /// <summary>Whether local engines can run there.</summary>
    public bool IsIsolationReady { get; init; }

    /// <summary>What is missing for them.</summary>
    public string? IsolationProblem { get; init; }
}
