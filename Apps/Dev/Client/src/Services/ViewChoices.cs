namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Remembers in the browser how things were last looked at, so that neither moving about nor loading the page again
/// undoes the choice.
/// </summary>
internal interface IViewChoices
{
    /// <summary>Finds the choice made for a list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether it is shown as a board, or null where nothing was chosen.</returns>
    Task<bool?> Find(string list, CancellationToken cancellation = default);

    /// <summary>Keeps a choice.</summary>
    /// <param name="list">The list.</param>
    /// <param name="isBoard">Whether it is shown as a board.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task that completes once it is kept.</returns>
    Task Keep(string list, bool isBoard, CancellationToken cancellation = default);

    /// <summary>Finds whether the suites list was last showing all of them.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether it was, which it is not until chosen.</returns>
    Task<bool> FindAllSuites(CancellationToken cancellation = default);

    /// <summary>Keeps whether the suites list shows all of them.</summary>
    /// <param name="isAll">Whether it does.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task that completes once it is kept.</returns>
    Task KeepAllSuites(bool isAll, CancellationToken cancellation = default);

    /// <summary>Finds the sections of a page collapsed last.</summary>
    /// <param name="page">The kind of page.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Their names.</returns>
    Task<IReadOnlyList<string>> FindCollapsed(string page = "change", CancellationToken cancellation = default);

    /// <summary>Keeps which sections of a page are collapsed.</summary>
    /// <param name="sections">Their names.</param>
    /// <param name="page">The kind of page.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task that completes once it is kept.</returns>
    Task KeepCollapsed(IEnumerable<string> sections, string page = "change", CancellationToken cancellation = default);

    /// <summary>Finds whether long lines were last wrapped.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether they are, which they are until chosen otherwise.</returns>
    Task<bool> FindWrap(CancellationToken cancellation = default);

    /// <summary>Keeps whether long lines are wrapped.</summary>
    /// <param name="wraps">Whether they are.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task that completes once it is kept.</returns>
    Task KeepWrap(bool wraps, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="script">The browser, whose storage holds the choices.</param>
internal sealed class ViewChoices(IJSRuntime script) : IViewChoices
{
    private readonly string board = "board";

    private readonly string collapsed = "collapsed";

    private readonly string wrap = "word-wrap";

    private readonly string suites = "suites-listed";

    /// <inheritdoc />
    public async Task<bool?> Find(string list, CancellationToken cancellation = default)
        => await script.InvokeAsync<string?>("localStorage.getItem", cancellation, Name(list)) is { } kept ? kept == board : null;

    /// <inheritdoc />
    public async Task Keep(string list, bool isBoard, CancellationToken cancellation = default)
        => await script.InvokeVoidAsync("localStorage.setItem", cancellation, Name(list), isBoard ? board : "list");

    /// <inheritdoc />
    public async Task<bool> FindAllSuites(CancellationToken cancellation = default)
        => await script.InvokeAsync<string?>("localStorage.getItem", cancellation, suites) == "all";

    /// <inheritdoc />
    public async Task KeepAllSuites(bool isAll, CancellationToken cancellation = default)
        => await script.InvokeVoidAsync("localStorage.setItem", cancellation, suites, isAll ? "all" : "tracked");

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> FindCollapsed(string page = "change", CancellationToken cancellation = default)
        => (await script.InvokeAsync<string?>("localStorage.getItem", cancellation, $"{page}-{collapsed}"))?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <inheritdoc />
    public async Task KeepCollapsed(IEnumerable<string> sections, string page = "change", CancellationToken cancellation = default)
        => await script.InvokeVoidAsync("localStorage.setItem", cancellation, $"{page}-{collapsed}", string.Join(' ', sections));

    /// <inheritdoc />
    public async Task<bool> FindWrap(CancellationToken cancellation = default)
        => await script.InvokeAsync<string?>("localStorage.getItem", cancellation, wrap) != "off";

    /// <inheritdoc />
    public async Task KeepWrap(bool wraps, CancellationToken cancellation = default)
        => await script.InvokeVoidAsync("localStorage.setItem", cancellation, wrap, wraps ? "on" : "off");

    private string Name(string list) => $"changes-view {list}";
}
