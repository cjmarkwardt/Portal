namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Changes of a suite the viewer may see.
/// </summary>
public sealed record ListChanges : IRequest<ChangeList>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Only of this product.</summary>
    public string? ProductId { get; init; }

    /// <summary>Only of this line.</summary>
    public string? LineId { get; init; }

    /// <summary>Only in this state.</summary>
    public ChangeState? State { get; init; }

    /// <summary>Only with this label.</summary>
    public string? LabelId { get; init; }

    /// <summary>Only matching this text.</summary>
    public string? Text { get; init; }

    /// <summary>Only these, each group a page at a time, or none for all at once.</summary>
    public IReadOnlyList<ChangeGroup> Groups { get; init; } = [];
}
