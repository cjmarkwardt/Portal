namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The version of what there is.
/// </summary>
public sealed record WaitResult
{
    /// <summary>The version.</summary>
    public required long Version { get; init; }
}
