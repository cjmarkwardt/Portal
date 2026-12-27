namespace Markwardt.Portal.Dev;

/// <summary>A notification.</summary>
internal sealed record NotificationData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>For whom.</summary>
    public string UserId { get; set; } = "";

    /// <summary>Title.</summary>
    public string Title { get; set; } = "";

    /// <summary>Text.</summary>
    public string Text { get; set; } = "";

    /// <summary>Where it leads.</summary>
    public string Url { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Seen.</summary>
    public bool IsRead { get; set; }
}
