namespace Markwardt.Portal.Dev.Shared;

/// <summary>Says that a request for images is over, so that nothing of it needs to be kept.</summary>
public sealed record DropImages : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>The request.</summary>
    public required string RequestId { get; init; }
}
