namespace Markwardt.Portal.Dev;

/// <summary>A file attached by someone whose uploads are limited, counted against the limits.</summary>
internal sealed record UploadData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The account.</summary>
    public string UserId { get; set; } = "";

    /// <summary>The hash of its address, or null when there is none.</summary>
    public string? Address { get; set; }

    /// <summary>Bytes.</summary>
    public long Size { get; set; }

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }
}
