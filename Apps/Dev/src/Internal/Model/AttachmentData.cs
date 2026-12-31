namespace Markwardt.Portal.Dev;

/// <summary>An attached file.</summary>
internal sealed record AttachmentData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The file name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Bytes.</summary>
    public long Size { get; set; }

    /// <summary>Who added it.</summary>
    public string UserId { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Gets or sets whether something has used it, after which it goes once nothing does.</summary>
    public bool IsUsed { get; set; }
}
