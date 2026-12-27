namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A search hit.
/// </summary>
public sealed record SearchHit
{
    /// <summary>The file.</summary>
    public required string Path { get; init; }

    /// <summary>The line number for a content hit.</summary>
    public int? Line { get; init; }

    /// <summary>The line's text.</summary>
    public string? Text { get; init; }
}
