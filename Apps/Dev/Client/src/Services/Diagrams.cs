namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// The mermaid diagrams drawn so far.
/// </summary>
internal interface IDiagrams
{
    /// <summary>Draws a diagram as a picture that can run nothing.</summary>
    /// <param name="source">The diagram.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A data URL of the SVG.</returns>
    /// <exception cref="DevError">It cannot be drawn.</exception>
    Task<string> Draw(string source, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Diagrams(IDevApi api) : IDiagrams
{
    private readonly Dictionary<string, string> drawn = [];

    /// <inheritdoc />
    public async Task<string> Draw(string source, CancellationToken cancellation = default)
    {
        if (!drawn.TryGetValue(source, out string? url))
        {
            string svg = (await api.Send(new DrawDiagram { Source = source }, cancellation)).Text;
            url = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
            drawn[source] = url;
        }

        return url;
    }
}
