namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has a change depend on another, or changes how strictly it does.
/// </summary>
public sealed record SetDependency : IRequest<Done>
{
    /// <summary>The change that waits.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The change depended on.</summary>
    public required string OnChangeId { get; init; }

    /// <summary>Whether no work is done until it is merged and in the files, rather than only completing and merging.</summary>
    public bool Strict { get; init; }
}
