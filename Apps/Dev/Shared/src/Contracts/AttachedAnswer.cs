namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An answer of a side chat attached to a prompt, with what was asked, as they were when attached.
/// </summary>
public sealed record AttachedAnswer
{
    /// <summary>The answer.</summary>
    public required string Id { get; init; }

    /// <summary>Who asked.</summary>
    public required Person Asker { get; init; }

    /// <summary>The question.</summary>
    public required string Question { get; init; }

    /// <summary>The answer, in markdown.</summary>
    public required string Answer { get; init; }

    /// <summary>When the files it was made from were as they were.</summary>
    public DateTimeOffset FilesTime { get; init; }
}
