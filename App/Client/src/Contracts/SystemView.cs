namespace Markwardt.Portal.Api;

/// <summary>
/// The portal itself.
/// </summary>
public sealed record SystemView
{
    /// <summary>Gets the version.</summary>
    public required string Version { get; init; }

    /// <summary>Gets a value indicating whether it can replace itself.</summary>
    public bool CanUpdate { get; init; }

    /// <summary>Gets the newest version seen.</summary>
    public string? Latest { get; init; }

    /// <summary>Gets the version on offer.</summary>
    public string? Update { get; init; }

    /// <summary>Gets the version that waits.</summary>
    public string? Queued { get; init; }

    /// <summary>Gets why the last update was taken back.</summary>
    public string? Failure { get; init; }

    /// <summary>Gets a value indicating whether a GitHub token is saved.</summary>
    public bool HasToken { get; init; }

    /// <summary>Gets a value indicating whether local administration is on.</summary>
    public bool LocalAdmin { get; init; }

    /// <summary>Gets its address.</summary>
    public required string LocalUrl { get; init; }

    /// <summary>Gets the updates that wait for a restart.</summary>
    public required IReadOnlyList<WaitingUpdate> Waiting { get; init; }
}
