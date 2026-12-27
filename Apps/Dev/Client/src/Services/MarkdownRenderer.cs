namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Turns markdown written by anyone into markup that is safe to show.
/// </summary>
internal interface IMarkdown
{
    /// <summary>Renders markdown, keeping mermaid blocks apart so that they can be drawn.</summary>
    /// <param name="text">The markdown.</param>
    /// <returns>The pieces in order.</returns>
    IReadOnlyList<MarkdownPart> Render(string text);
}

/// <inheritdoc />
internal sealed class MarkdownRenderer : IMarkdown
{
    // Only these, as some extensions let a text set attributes of the elements it makes.
    private readonly MarkdownPipeline pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UsePipeTables()
        .UseEmphasisExtras()
        .UseTaskLists()
        .UseAutoLinks()
        .UseSoftlineBreakAsHardlineBreak()
        .Build();

    private readonly string[] schemes = ["http", "https", "mailto"];

    /// <inheritdoc />
    public IReadOnlyList<MarkdownPart> Render(string text)
    {
        MarkdownDocument document = Markdig.Markdown.Parse(text, pipeline);
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            // A picture from elsewhere would tell its host who reads this, so it stays a link.
            link.IsImage = false;
            link.GetDynamicUrl = null;
            if (!IsSafe(link.Url))
            {
                link.Url = "#";
            }
            else if (link.FirstChild is null)
            {
                link.AppendChild(new LiteralInline(link.Url ?? string.Empty));
            }
        }

        foreach (AutolinkInline link in document.Descendants<AutolinkInline>().ToList())
        {
            if (!link.IsEmail && !IsSafe(link.Url))
            {
                link.ReplaceBy(new LiteralInline(link.Url));
            }
        }

        List<MarkdownPart> parts = [];
        StringWriter writer = new();
        Markdig.Renderers.HtmlRenderer renderer = new(writer);
        pipeline.Setup(renderer);

        void Flush()
        {
            if (writer.GetStringBuilder().Length > 0)
            {
                parts.Add(new() { Html = writer.ToString() });
                writer.GetStringBuilder().Clear();
            }
        }

        foreach (Block block in document)
        {
            if (block is Markdig.Syntax.FencedCodeBlock code && code.Info?.Trim().Equals("mermaid", StringComparison.OrdinalIgnoreCase) == true)
            {
                Flush();
                parts.Add(new() { Diagram = code.Lines.ToString() });
            }
            else
            {
                renderer.Render(block);
                writer.Flush();
            }
        }

        Flush();
        return parts;
    }

    private bool IsSafe(string? url)
    {
        if (url is null)
        {
            return false;
        }

        int colon = url.IndexOf(':', StringComparison.Ordinal);
        int path = url.IndexOfAny(['/', '?', '#']);
        return colon < 0 || (path >= 0 && path < colon) || schemes.Contains(url[..colon], StringComparer.OrdinalIgnoreCase);
    }
}
