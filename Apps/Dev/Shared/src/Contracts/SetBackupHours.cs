namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets the time between backups.
/// </summary>
public sealed record SetBackupHours : IRequest<Done>
{
    /// <summary>Hours between backups.</summary>
    public required int Hours { get; init; }
}
