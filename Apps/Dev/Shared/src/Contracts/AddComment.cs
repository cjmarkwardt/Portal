namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Comments on a change, a changed line or a mission.
/// </summary>
public sealed record AddComment : IRequest<Done>
{
    /// <summary>The change whose discussion it is.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The mission whose discussion it is, where it is no change's.</summary>
    public string? CycleId { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];

    /// <summary>A changed file.</summary>
    public string? File { get; init; }

    /// <summary>A line of it.</summary>
    public int? Line { get; init; }
}
