namespace Markwardt.Portal.Dev;

/// <summary>Work a runner pushed during a turn, which is not taken in unless the turn is cut off.</summary>
internal sealed record UnappliedData
{
    /// <summary>Gets or sets the job that pushed it.</summary>
    public required string JobId { get; set; }

    /// <summary>Gets or sets the commit pushed, null for what an earlier version kept, which cannot be taken in.</summary>
    public string? Commit { get; set; }

    /// <summary>Gets or sets when it was pushed.</summary>
    public DateTimeOffset Time { get; set; }
}
