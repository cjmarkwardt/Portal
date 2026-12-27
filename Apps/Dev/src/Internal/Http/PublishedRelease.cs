namespace Markwardt.Portal.Dev;

/// <summary>A release as the public API gives it.</summary>
internal sealed record PublishedRelease
{
    /// <summary>Its version.</summary>
    public required string Version { get; init; }

    /// <summary>When it was made.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Its notes.</summary>
    public required string Notes { get; init; }

    /// <summary>Its highlights.</summary>
    public required string Summary { get; init; }

    /// <summary>Its files, none once retired.</summary>
    public required IReadOnlyList<PublishedFile> Files { get; init; }

    /// <summary>The versions of other products it goes with.</summary>
    public required IReadOnlyList<VersionLink> Links { get; init; }
}
