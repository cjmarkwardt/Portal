namespace Markwardt.Portal.Dev;

/// <summary>A prepared or queued prompt.</summary>
internal sealed record PromptData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>Who wrote it last.</summary>
    public string AuthorId { get; set; } = "";

    /// <summary>Files.</summary>
    public List<string> AttachmentIds { get; set; } = [];

    /// <summary>The first prepared prompt.</summary>
    public bool IsFirst { get; set; }

    /// <summary>Who edits it.</summary>
    public string? LockedById { get; set; }

    /// <summary>When the lock lapses.</summary>
    public DateTimeOffset LockedUntil { get; set; }

    /// <summary>Users let edit it.</summary>
    public HashSet<string> EditorIds { get; set; } = [];

    /// <summary>Who queued it.</summary>
    public string? UserId { get; set; }

    /// <summary>Model for the work.</summary>
    public string? Model { get; set; }

    /// <summary>Effort for the work.</summary>
    public string? Effort { get; set; }

    /// <summary>Whether it was sent to work that no longer took it.</summary>
    public bool IsReturned { get; set; }

    /// <summary>Whether it is of work paused before the AI had it, which dropping the work abandons.</summary>
    public bool IsOfPausedWork { get; set; }
}
