namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reports a bug, idea or task, with whatever of its handling the reporter's permissions let them settle at once.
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

    /// <summary>The engine to lock the change to, or null for the default.</summary>
    public string? EngineId { get; init; }

    /// <summary>The model of the change's work, or null for the engine's default.</summary>
    public string? Model { get; init; }

    /// <summary>The effort of the change's work, or null for the engine's default.</summary>
    public string? Effort { get; init; }

    /// <summary>Whether the AI starts on the report at once.</summary>
    public bool Start { get; init; } = false;

    /// <summary>Whether it completes by itself once its work is done.</summary>
    public bool AutoComplete { get; init; } = false;

    /// <summary>Whether it merges by itself once complete.</summary>
    public bool AutoMerge { get; init; } = false;

    /// <summary>Its labels.</summary>
    public IReadOnlyList<string> LabelIds { get; init; } = [];
}
