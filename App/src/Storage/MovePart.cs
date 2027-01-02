namespace Markwardt.Portal;

/// <summary>
/// The entries of one folder that move to another.
/// </summary>
internal sealed record MovePart
{
    /// <summary>Gets the folder they are in.</summary>
    public required string From { get; init; }

    /// <summary>Gets the folder they go to.</summary>
    public required string To { get; init; }

    /// <summary>Gets their names, none of which was in the target.</summary>
    public required IReadOnlyList<string> Names { get; init; }

    /// <summary>Gets a value indicating whether they are renamed, both folders being on one drive, rather than copied.</summary>
    public bool IsRenamed { get; init; }
}
