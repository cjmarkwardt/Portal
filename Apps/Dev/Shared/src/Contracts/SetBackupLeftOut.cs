namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Leaves a suite out of backups, or puts it back in.
/// </summary>
public sealed record SetBackupLeftOut : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Whether it is left out.</summary>
    public required bool IsLeftOut { get; init; }
}
