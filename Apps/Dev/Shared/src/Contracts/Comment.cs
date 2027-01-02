namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A comment of a change's or mission's discussion.
/// </summary>
public sealed record Comment
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Who wrote it.</summary>
    public required Person Author { get; init; }

    /// <summary>The text, in markdown.</summary>
    public required string Text { get; init; }

    /// <summary>When.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<Attachment> Attachments { get; init; } = [];

    /// <summary>The changed file it is on.</summary>
    public string? File { get; init; }

    /// <summary>The line of that file.</summary>
    public int? Line { get; init; }

    /// <summary>Whether the viewer may edit it.</summary>
    public bool CanEdit { get; init; } = false;

    /// <summary>Whether the viewer may delete it.</summary>
    public bool CanDelete { get; init; } = false;

    /// <summary>Whether the viewer may ban its author from the suite.</summary>
    public bool CanBan { get; init; } = false;
}
