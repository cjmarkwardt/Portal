namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What releasing a line would make.
/// </summary>
public sealed record PreviewRelease : IRequest<ReleasePreview>
{
    /// <summary>The line.</summary>
    public required string LineId { get; init; }
}
