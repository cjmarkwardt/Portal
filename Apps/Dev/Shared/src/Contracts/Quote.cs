namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A comment, or the report, quoted in a prompt: it can be taken out but not edited.
/// </summary>
public sealed record Quote
{
    /// <summary>The comment, or <see cref="ReportId" /> for what the change was reported with.</summary>
    public required string Id { get; init; }

    /// <summary>Who wrote it.</summary>
    public required Person Author { get; init; }

    /// <summary>The role they had when they wrote it.</summary>
    public required Role Role { get; init; }

    /// <summary>The text, as it was when quoted.</summary>
    public required string Text { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<Attachment> Attachments { get; init; } = [];

    /// <summary>The changed file the comment is on.</summary>
    public string? File { get; init; }

    /// <summary>The line of that file.</summary>
    public int? Line { get; init; }

    /// <summary>Gets the identifier under which the report is quoted.</summary>
    public static string ReportId { get; } = "report";
}
