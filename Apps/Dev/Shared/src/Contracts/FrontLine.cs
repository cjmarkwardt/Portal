namespace Markwardt.Portal.Dev.Shared;

/// <summary>A line as a product's git address shows it.</summary>
public sealed record FrontLine
{
    /// <summary>Gets the line.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name of its branch.</summary>
    public required string Branch { get; init; }

    /// <summary>Gets its published releases that are not retired, newest first.</summary>
    public IReadOnlyList<ReleaseSummary> Releases { get; init; } = [];
}
