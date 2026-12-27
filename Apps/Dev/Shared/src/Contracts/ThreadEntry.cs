namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An entry of a change's AI thread.
/// </summary>
public sealed record ThreadEntry
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>What it is.</summary>
    public required ThreadEntryKind Kind { get; init; }

    /// <summary>Who sent it, Dev for the AI's own.</summary>
    public required Person Author { get; init; }

    /// <summary>The text, in markdown.</summary>
    public required string Text { get; init; }

    /// <summary>When.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<Attachment> Attachments { get; init; } = [];

    /// <summary>The engine that ran it.</summary>
    public string? EngineName { get; init; }
}
