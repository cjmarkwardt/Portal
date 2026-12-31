namespace Markwardt.Portal;

/// <summary>
/// A portal backup that is there.
/// </summary>
/// <param name="Name">The name of its folder.</param>
/// <param name="Manifest">What it says of itself.</param>
internal sealed record StoredBackup(string Name, BackupManifest Manifest);
