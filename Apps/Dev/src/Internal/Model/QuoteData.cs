namespace Markwardt.Portal.Dev;

/// <summary>A comment, or what a change was reported with, as it was quoted in a prompt.</summary>
internal sealed record QuoteData
{
    /// <summary>The comment, or the identifier under which the report is quoted.</summary>
    public required string Id { get; set; }

    /// <summary>Who wrote it.</summary>
    public string AuthorId { get; set; } = "";

    /// <summary>The role they had when they wrote it.</summary>
    public Role AuthorRole { get; set; }

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>Files.</summary>
    public List<string> AttachmentIds { get; set; } = [];

    /// <summary>A changed file.</summary>
    public string? File { get; set; }

    /// <summary>A line.</summary>
    public int? Line { get; set; }
}
