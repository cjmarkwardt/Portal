namespace Markwardt.Portal.Dev;

/// <summary>A report or comment by someone with no role, counted against the day's limit.</summary>
internal sealed record PostData
{
    /// <summary>The account.</summary>
    public string UserId { get; set; } = "";

    /// <summary>The hash of its address, or null when there is none.</summary>
    public string? Address { get; set; }

    /// <summary>Whether it is a report rather than a comment.</summary>
    public bool IsReport { get; set; }

    /// <summary>The product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }
}
