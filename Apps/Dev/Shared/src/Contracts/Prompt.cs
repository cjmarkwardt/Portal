namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A prepared or queued prompt.
/// </summary>
public sealed record Prompt
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }

    /// <summary>Who wrote it last.</summary>
    public required Person Author { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<Attachment> Attachments { get; init; } = [];

    /// <summary>Who is editing it.</summary>
    public Person? LockedBy { get; init; }

    /// <summary>Whether the viewer may edit it.</summary>
    public bool CanEdit { get; init; } = false;

    /// <summary>Whether it is the change's first prepared prompt.</summary>
    public bool IsFirst { get; init; } = false;
}
