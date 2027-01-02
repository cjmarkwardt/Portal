namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Says that the images work asked for are in the folder of its request, or why there are none.
/// </summary>
public sealed record AnswerImage : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>The request, as <see cref="WorkerEvent.Image" /> names it.</summary>
    public required string RequestId { get; init; }

    /// <summary>The images, in the order of their files.</summary>
    public IReadOnlyList<MadeImage> Images { get; init; } = [];

    /// <summary>Why there are none.</summary>
    public string? Problem { get; init; }
}
