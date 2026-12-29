namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Finishes a prepared update with the files that were altered, unless conflicts are left in them.
/// </summary>
public sealed record ApplyUpdate : IRequest<CheckpointResult>
{
    /// <summary>What was altered, as of work done away from the server.</summary>
    public required ApplyWork Work { get; init; }
}
