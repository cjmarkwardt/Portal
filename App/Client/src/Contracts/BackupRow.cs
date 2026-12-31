namespace Markwardt.Portal.Api;

/// <summary>
/// A portal backup.
/// </summary>
public sealed record BackupRow
{
    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets when it was made.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Gets the version of the portal that made it.</summary>
    public required string Version { get; init; }

    /// <summary>Gets a value indicating whether it was made just before a restore.</summary>
    public bool IsBeforeRestore { get; init; }
}
