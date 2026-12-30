namespace Markwardt.Portal.Dev;

/// <summary>The approval of a deploy script, which Dev keeps apart from the product's files.</summary>
internal sealed record DeployApproval
{
    /// <summary>The checksum of the content.</summary>
    public string Hash { get; set; } = "";

    /// <summary>The content, to show what changed since.</summary>
    public string Content { get; set; } = "";

    /// <summary>Who approved it.</summary>
    public string UserId { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }
}
