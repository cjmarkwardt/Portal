namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Recreates a suite from a backup.
/// </summary>
public sealed record RestoreBackup : IRequest<IdResult>
{
    /// <summary>The backup.</summary>
    public required string BackupFolder { get; init; }

    /// <summary>The folder to store it in.</summary>
    public required string Location { get; init; }
}
