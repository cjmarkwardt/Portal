namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks what turning a suite into a single product suite would change, which is refused where it cannot be done.
/// </summary>
public sealed record PreviewSingleProduct : IRequest<SingleProductPreview>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
