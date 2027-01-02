namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Turns markdown written by anyone into markup that is safe to show.
/// </summary>
internal interface IMarkdown
{
    /// <summary>Renders markdown to parts.</summary>
    /// <param name="text">The markdown.</param>
    /// <param name="pictures">What to show for pictures the text takes from beside itself, by their address as written.</param>
    /// <param name="file">The file the text is, when it is one: its lines are joined as on GitHub, and it links within the files.</param>
    /// <returns>The parts.</returns>
    IReadOnlyList<MarkdownPart> Render(string text, IReadOnlyDictionary<string, string>? pictures = null, FileDocument? file = null);

    /// <summary>Finds the blocks of code a file holds that name their language.</summary>
    /// <param name="text">The markdown.</param>
    /// <returns>Their languages and code.</returns>
    IReadOnlyList<(string Language, string Code)> Codes(string text);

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

/// <summary>
/// A markdown file among others.
/// </summary>
internal sealed record FileDocument
{
    /// <summary>Gets its path.</summary>
    public required string Path { get; init; }

    /// <summary>Gets what makes the address of a file or folder, and of a heading of it.</summary>
    public required Func<string, string?, string> Link { get; init; }

    /// <summary>Gets what sets the identifiers of its headings apart from everything else on the page.</summary>
    public string Prefix { get; init; } = string.Empty;

    /// <summary>Gets the blocks of code as colored markup, by language and code.</summary>
    public IReadOnlyDictionary<(string Language, string Code), string> Highlighted { get; init; } = new Dictionary<(string Language, string Code), string>();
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

    // Headings of a file have identifiers, named as on GitHub, so that links to its sections find them.
    private readonly MarkdownPipeline filePipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UsePipeTables()
        .UseEmphasisExtras()
        .UseTaskLists()
        .UseAutoLinks()
        .UseAutoIdentifiers(Markdig.Extensions.AutoIdentifiers.AutoIdentifierOptions.GitHub)
        .Build();

    private readonly string[] schemes = ["http", "https", "mailto"];

    /// <inheritdoc />
    public IReadOnlyList<MarkdownPart> Render(string text, IReadOnlyDictionary<string, string>? pictures = null, FileDocument? file = null)
    {
        MarkdownPipeline used = file is null ? pipeline : filePipeline;
        MarkdownDocument document = Markdig.Markdown.Parse(text, used);
        if (file is not null)
        {
            foreach (HeadingBlock heading in document.Descendants<HeadingBlock>())
            {
                if (heading.TryGetAttributes()?.Id is { Length: > 0 } id)
                {
                    heading.GetAttributes().Id = $"{file.Prefix}md-{id}";
                }
            }
        }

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
            string? written = link.GetDynamicUrl?.Invoke() ?? link.Url;
            link.GetDynamicUrl = null;
            if (file is not null)
            {
                link.Url = Within(file, written);
            }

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
        used.Setup(renderer);
        if (file is not null)
        {
            renderer.ObjectRenderers.Replace<Markdig.Renderers.Html.CodeBlockRenderer>(new HighlightedCode(file.Highlighted));
        }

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
    public IReadOnlyList<(string Language, string Code)> Codes(string text)
        => [.. Markdig.Markdown.Parse(text, filePipeline).Descendants<Markdig.Syntax.FencedCodeBlock>()
            .Select(block => (Language: Language(block), Code: block.Lines.ToString()))
            .Where(block => block.Language.Length > 0 && block.Language != "mermaid")
            .Distinct()];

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

    // The name a block of code says its language is, which may be followed by more.
    private static string Language(Markdig.Syntax.FencedCodeBlock block)
        => block.Info?.Split(' ', '{')[0].ToLowerInvariant() ?? string.Empty;

    // Where a link of a file leads: to a heading of it, to another file, out of the files, or away.
    private string? Within(FileDocument file, string? url)
    {
        if (url is ['#', .. string heading])
        {
            return file.Link(file.Path, Uri.UnescapeDataString(heading));
        }

        if (!IsBeside(url))
        {
            return url;
        }

        string[] halves = url!.Split('#', 2);
        // One that leads out of the files leads nowhere: to the file it is in.
        return Locate(file.Path, halves[0]) is { } path ? file.Link(path, halves.Length > 1 ? Uri.UnescapeDataString(halves[1]) : null) : file.Link(file.Path, null);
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

    // Code whose language was colored beforehand is written as that.
    private sealed class HighlightedCode(IReadOnlyDictionary<(string Language, string Code), string> highlighted) : Markdig.Renderers.Html.CodeBlockRenderer
    {
        protected override void Write(Markdig.Renderers.HtmlRenderer renderer, Markdig.Syntax.CodeBlock obj)
        {
            if (obj is Markdig.Syntax.FencedCodeBlock block && highlighted.TryGetValue((Language(block), block.Lines.ToString()), out string? markup))
            {
                renderer.EnsureLine();
                renderer.Write("<pre><code>").Write(markup).Write("</code></pre>");
                renderer.EnsureLine();
                return;
            }

            base.Write(renderer, obj);
        }
    }
}
