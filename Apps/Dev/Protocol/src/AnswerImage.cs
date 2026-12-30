namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Gives work the images it asked for, or says why there are none.
/// </summary>
public sealed record AnswerImage : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>The request, as <see cref="WorkerEvent.Image" /> names it.</summary>
    public required string RequestId { get; init; }

    /// <summary>The images, each as base64.</summary>
    public IReadOnlyList<string> Images { get; init; } = [];

    /// <summary>Why there are none.</summary>
    public string? Problem { get; init; }
}
