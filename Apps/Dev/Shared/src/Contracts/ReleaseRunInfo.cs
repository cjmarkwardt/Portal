namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// One run of a script of a release.
/// </summary>
public sealed record ReleaseRunInfo
{
    /// <summary>The script.</summary>
    public required ReleaseStep Step { get; init; }

    /// <summary>Who it was run for.</summary>
    public required Person User { get; init; }

    /// <summary>The checkpoint it ran on.</summary>
    public required string Commit { get; init; }

    /// <summary>When it ended.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Whether it succeeded.</summary>
    public required bool IsSuccess { get; init; }
}
