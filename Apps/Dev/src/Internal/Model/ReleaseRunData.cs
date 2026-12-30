namespace Markwardt.Portal.Dev;

/// <summary>A run of a script of a release.</summary>
internal sealed record ReleaseRunData
{
    /// <summary>The script.</summary>
    public ReleaseStep Step { get; set; }

    /// <summary>Who it was run for.</summary>
    public string UserId { get; set; } = "";

    /// <summary>The checkpoint.</summary>
    public string Commit { get; set; } = "";

    /// <summary>When it ended.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Whether it succeeded.</summary>
    public bool IsSuccess { get; set; }
}
