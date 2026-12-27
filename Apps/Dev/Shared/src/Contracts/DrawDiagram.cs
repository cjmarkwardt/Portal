namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Draws a mermaid diagram as SVG.
/// </summary>
public sealed record DrawDiagram : IRequest<TextResult>
{
    /// <summary>The diagram.</summary>
    public required string Source { get; init; }
}
