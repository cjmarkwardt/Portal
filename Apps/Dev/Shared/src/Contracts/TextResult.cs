namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A text.
/// </summary>
public sealed record TextResult
{
    /// <summary>The text.</summary>
    public required string Text { get; init; }
}
