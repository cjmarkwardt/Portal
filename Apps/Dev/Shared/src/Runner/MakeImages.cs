namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has the image engine of a job make images, wherever it is, once the files given with it are sent. It is asked again,
/// the same, until the answer is done.
/// </summary>
public sealed record MakeImages : IRequest<ImageAnswer>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>What to make.</summary>
    public required ImageRequest Image { get; init; }
}

/// <summary>
/// The images, or why there are none.
/// </summary>
public sealed record ImageAnswer
{
    /// <summary>Whether this is the end of it.</summary>
    public bool IsDone { get; init; }

    /// <summary>The images made, in the order of their files.</summary>
    public IReadOnlyList<MadeImage> Images { get; init; } = [];

    /// <summary>Why none were made, or none can be had.</summary>
    public string? Problem { get; init; }
}
