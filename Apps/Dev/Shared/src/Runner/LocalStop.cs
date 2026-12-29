namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has the runner of this computer stop a local run at once.
/// </summary>
public sealed record LocalStop : IRequest<Done>
{
    /// <summary>The run.</summary>
    public required string RunId { get; init; }
}
