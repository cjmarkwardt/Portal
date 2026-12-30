namespace Markwardt.Portal.Dev.Shared;

/// <summary>Sets whether others may prompt one change on the person's own agent.</summary>
public sealed record SetOthersCanUse : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether they may.</summary>
    public required bool Allowed { get; init; }
}
