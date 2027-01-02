namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Colors code by its language.
/// </summary>
internal interface IHighlighter
{
    /// <summary>Marks up code for the colors of its language.</summary>
    /// <param name="code">The code.</param>
    /// <param name="language">The language, by its name or another it goes by.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The code as markup that is safe to show, or null where the language is not known or nothing can color it.</returns>
    Task<string?> Highlight(string code, string language, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="script">The browser, which colors it.</param>
internal sealed class Highlighter(IJSRuntime script) : IHighlighter, IAsyncDisposable
{
    // The file keeps its name from version to version, so a copy a browser still holds would miss what is new in it.
    private readonly string address = $"./_content/Markwardt.Portal.Dev.Client/js/highlight.js?v={typeof(Highlighter).Assembly.ManifestModule.ModuleVersionId:N}";

    private IJSObjectReference? loaded;

    /// <inheritdoc />
    public async Task<string?> Highlight(string code, string language, CancellationToken cancellation = default)
    {
        try
        {
            loaded ??= await script.InvokeAsync<IJSObjectReference>("import", cancellation, address);
            string? markup = await loaded.InvokeAsync<string?>("highlight", cancellation, code, language);
            return markup?.OnlySpans;
        }
        catch (JSException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (loaded is not null)
        {
            await loaded.DisposeAsync();
        }
    }
}
