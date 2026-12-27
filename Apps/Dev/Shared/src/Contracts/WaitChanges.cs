namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Returns when something the viewer could see changed after a version, or after a while.
/// </summary>
public sealed record WaitChanges : IRequest<WaitResult>
{
    /// <summary>The version already seen.</summary>
    public long After { get; init; } = 0;
}
