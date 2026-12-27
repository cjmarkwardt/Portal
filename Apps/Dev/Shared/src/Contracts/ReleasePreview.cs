namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What releasing a line would make.
/// </summary>
public sealed record ReleasePreview
{
    /// <summary>The version it would get.</summary>
    public required string Version { get; init; }

    /// <summary>What would be listed.</summary>
    public IReadOnlyList<ReleasedChange> Changes { get; init; } = [];

    /// <summary>Links filled in from the lines used.</summary>
    public IReadOnlyList<VersionLink> Links { get; init; } = [];

    /// <summary>Versions that can be linked in addition.</summary>
    public IReadOnlyList<VersionLink> OtherLinks { get; init; } = [];

    /// <summary>Used lines that need releasing first.</summary>
    public IReadOnlyList<UsedLine> ReleaseFirst { get; init; } = [];

    /// <summary>Such as there being no check.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Why it cannot be released now.</summary>
    public string? Blocked { get; init; }
}
