namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Edits what a change was reported with, by whoever reported it.
/// </summary>
public sealed record EditReport : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }
}
