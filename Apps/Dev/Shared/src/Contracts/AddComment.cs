namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Comments on a change or a changed line.
/// </summary>
public sealed record AddComment : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];

    /// <summary>A changed file.</summary>
    public string? File { get; init; }

    /// <summary>A line of it.</summary>
    public int? Line { get; init; }
}
