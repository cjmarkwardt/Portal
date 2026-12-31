namespace Markwardt.Portal.Api;

/// <summary>
/// The backup to restore.
/// </summary>
public sealed record RestoreRequest
{
    /// <summary>Gets its name.</summary>
    public required string Backup { get; init; }
}
