namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// A piece of rendered markdown: markup, or a diagram to draw.
/// </summary>
internal sealed record MarkdownPart
{
    /// <summary>Gets the markup.</summary>
    public string? Html { get; init; }

    /// <summary>Gets the source of a mermaid diagram.</summary>
    public string? Diagram { get; init; }
}
