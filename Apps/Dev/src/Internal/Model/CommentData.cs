namespace Markwardt.Portal.Dev;

/// <summary>A comment.</summary>
internal sealed record CommentData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Who wrote it.</summary>
    public string AuthorId { get; set; } = "";

    /// <summary>Gets or sets the role they had when they wrote it.</summary>
    public Role AuthorRole { get; set; }

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Files.</summary>
    public List<string> AttachmentIds { get; set; } = [];

    /// <summary>A changed file.</summary>
    public string? File { get; set; }

    /// <summary>A line.</summary>
    public int? Line { get; set; }
}
