namespace Markwardt.Portal;

/// <summary>
/// What a portal backup says of itself.
/// </summary>
internal sealed record BackupManifest
{
    /// <summary>Gets when it was made.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Gets the version of the portal that made it.</summary>
    public required string Version { get; init; }

    /// <summary>Gets a value indicating whether it was made just before another was restored.</summary>
    public bool IsBeforeRestore { get; init; }

    /// <summary>Gets the modules that have a part in it.</summary>
    public required IReadOnlyList<string> Modules { get; init; }
}
