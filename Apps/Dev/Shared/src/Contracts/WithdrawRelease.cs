namespace Markwardt.Portal.Dev.Shared;

/// <summary>Gives up a release that waits for an agent.</summary>
public sealed record WithdrawRelease : IRequest<Done>
{
    /// <summary>The release.</summary>
    public required string ReleaseId { get; init; }
}
