namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Signs a runner in with a pairing code; the only runner request without a token.
/// </summary>
public sealed record PairRunner : IRequest<PairResult>
{
    /// <summary>The code.</summary>
    public required string Code { get; init; }

    /// <summary>The computer's name.</summary>
    public required string ComputerName { get; init; }

    /// <summary>linux or windows.</summary>
    public required string Platform { get; init; }
}
