namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reports a bug, idea or task, which makes a change in Report: a developer opens it before any work. It needs the
/// title, the discussion, or both.
/// </summary>
public sealed record SendReport : IRequest<IdResult>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The title, or empty for the first line of the discussion.</summary>
    public string Title { get; init; } = "";

    /// <summary>Its labels.</summary>
    public IReadOnlyList<string> LabelIds { get; init; } = [];

    /// <summary>What starts the change's discussion.</summary>
    public string Discussion { get; init; } = "";

    /// <summary>Files attached to the discussion.</summary>
    public IReadOnlyList<string> DiscussionAttachmentIds { get; init; } = [];

    /// <summary>The version the problem was seen in, on a maintained product.</summary>
    public string? SeenInVersion { get; init; }
}
