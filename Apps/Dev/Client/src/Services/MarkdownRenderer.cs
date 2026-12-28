namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Turns markdown written by anyone into markup that is safe to show.
/// </summary>
internal interface IMarkdown
{
    /// <summary>Renders markdown to parts.</summary>
    /// <param name="text">The markdown.</param>
    /// <param name="pictures">What to show for pictures the text takes from beside itself, by their address as written.</param>
    /// <returns>The parts.</returns>
    IReadOnlyList<MarkdownPart> Render(string text, IReadOnlyDictionary<string, string>? pictures = null);

    /// <summary>Finds the pictures a text takes from beside itself.</summary>
    /// <param name="text">The markdown.</param>
    /// <returns>Their addresses as written.</returns>
    IReadOnlyList<string> Pictures(string text);

    /// <summary>Finds the file an address written in a document means.</summary>
    /// <param name="file">The document.</param>
    /// <param name="address">The address.</param>
    /// <returns>The file, or null if the address leads out of the files.</returns>
    string? Locate(string file, string address);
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
    public IReadOnlyList<MarkdownPart> Render(string text, IReadOnlyDictionary<string, string>? pictures = null)
    {
        MarkdownDocument document = Markdig.Markdown.Parse(text, pipeline);
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (link.IsImage && link.Url is { } source && pictures?.TryGetValue(source, out string? picture) == true)
            {
                link.Url = picture;
                link.GetDynamicUrl = null;
                continue;
            }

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

    /// <inheritdoc />
    public IReadOnlyList<string> Pictures(string text)
        => [.. Markdig.Markdown.Parse(text, pipeline).Descendants<LinkInline>()
            .Where(link => link.IsImage && IsBeside(link.Url))
            .Select(link => link.Url!)
            .Distinct(StringComparer.Ordinal)];

    /// <inheritdoc />
    public string? Locate(string file, string address)
    {
        string path = Uri.UnescapeDataString(address.Split('?', '#')[0]);
        List<string> names = path.StartsWith('/') ? [] : [.. file.Split('/').SkipLast(1)];
        foreach (string name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (name == "..")
            {
                if (names.Count == 0)
                {
                    return null;
                }

                names.RemoveAt(names.Count - 1);
            }
            else if (name != ".")
            {
                names.Add(name);
            }
        }

        return names.Count > 0 ? string.Join('/', names) : null;
    }

    // Without a scheme or a host of its own.
    private bool IsBeside(string? url)
        => url is { Length: > 0 } && !url.StartsWith("//", StringComparison.Ordinal) && !url.StartsWith('#') && url.Split('/', '?', '#')[0].IndexOf(':', StringComparison.Ordinal) < 0;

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
