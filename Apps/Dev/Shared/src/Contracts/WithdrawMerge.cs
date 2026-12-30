namespace Markwardt.Portal.Dev.Shared;

/// <summary>Takes a waiting merge out of its line's queue.</summary>
public sealed record WithdrawMerge : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
