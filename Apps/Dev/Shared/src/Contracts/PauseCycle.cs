namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Pauses or resumes a mission. A paused one picks no changes; those it has made are left as they are.
/// </summary>
public sealed record PauseCycle : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The mission.</summary>
    public required string CycleId { get; init; }

    /// <summary>Whether it is to be paused.</summary>
    public required bool IsPaused { get; init; }
}
