namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks what answers at an address to show that it is the Dev that knows a token, without being given the token.
/// </summary>
public sealed record ProveServer : IRequest<ServerProof>
{
    /// <summary>The registration's identifier, or for a run <c>run.{suite}.{run}</c>.</summary>
    public required string Id { get; init; }

    /// <summary>What the proof is made over, new each time.</summary>
    public required string Nonce { get; init; }
}
