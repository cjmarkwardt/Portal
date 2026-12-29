namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change to depend on, chosen for a change being reported.
/// </summary>
public sealed record DependencyChoice
{
    /// <summary>The change depended on.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether no work is done until it is merged and in the files, rather than only completing and merging.</summary>
    public bool Strict { get; init; }
}
