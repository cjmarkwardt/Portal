namespace Markwardt.Portal;

/// <summary>
/// An installed app.
/// </summary>
internal sealed record AppRecord
{
    /// <summary>Gets what the installed release says about itself.</summary>
    public required PortalManifest Manifest { get; init; }

    /// <summary>Gets the identifier.</summary>
    public string Id => Manifest.Id;

    /// <summary>Gets where releases come from: a GitHub repository, or the address of a product in a release API.</summary>
    public required string Repository { get; init; }

    /// <summary>Gets the token the release API asks for.</summary>
    public string? SourceToken { get; init; }

    /// <summary>Gets a value indicating whether it comes with the portal, so that its versions are the portal's.</summary>
    public bool IsBundled { get; init; }

    /// <summary>Gets the subdomain the app is served on.</summary>
    public required string Subdomain { get; init; }

    /// <summary>Gets the installed version.</summary>
    public required string Version { get; init; }

    /// <summary>Gets the version installed before, which is kept.</summary>
    public string? PreviousVersion { get; init; }

    /// <summary>Gets the version that is downloaded and takes the app's place when the portal restarts.</summary>
    public string? PendingVersion { get; init; }

    /// <summary>Gets the newest version seen in the repository.</summary>
    public string? LatestVersion { get; init; }

    /// <summary>Gets a value indicating whether the app is meant to run.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Gets the sender name of the app's mail.</summary>
    public string? SenderName { get; init; }

    /// <summary>Gets the sender address of the app's mail.</summary>
    public string? SenderAddress { get; init; }

    /// <summary>Gets the version of the module library the installed release was built with.</summary>
    public string? LibraryVersion { get; init; }

    /// <summary>Gets what last went wrong.</summary>
    public string? Error { get; init; }

    /// <summary>Gets a value indicating whether a newer release is known that is not yet queued.</summary>
    public bool HasUpdate => ReleaseVersion.IsNewer(LatestVersion, Version) && LatestVersion != PendingVersion;
}
