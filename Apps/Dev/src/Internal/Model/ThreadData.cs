namespace Markwardt.Portal.Dev;

/// <summary>An entry of the AI thread.</summary>
internal sealed record ThreadData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>What it is.</summary>
    public ThreadEntryKind Kind { get; set; }

    /// <summary>Who, empty for Dev.</summary>
    public string AuthorId { get; set; } = "";

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Files.</summary>
    public List<string> AttachmentIds { get; set; } = [];

    /// <summary>The engine.</summary>
    public string? EngineName { get; set; }
}
