namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has the image engine of a job make images, wherever it is. It is asked again, the same, until the answer is done.
/// </summary>
public sealed record MakeImage : IRequest<ImageAnswer>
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

    /// <summary>The images made, as base64.</summary>
    public IReadOnlyList<string> Images { get; init; } = [];

    /// <summary>Why none were made.</summary>
    public string? Problem { get; init; }
}
