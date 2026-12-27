namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reports a bug, idea or task.
/// </summary>
public sealed record ReportChange : IRequest<IdResult>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line, if known.</summary>
    public string? LineId { get; init; }

    /// <summary>The report.</summary>
    public required string Text { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];

    /// <summary>The version the problem was seen in.</summary>
    public string? SeenInVersion { get; init; }
}
