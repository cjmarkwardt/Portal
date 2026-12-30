namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Remembers in the browser how each list of changes was last looked at, so that neither moving about nor loading the
/// page again undoes the choice.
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
}

/// <inheritdoc />
/// <param name="script">The browser, whose storage holds the choices.</param>
internal sealed class ViewChoices(IJSRuntime script) : IViewChoices
{
    private readonly string board = "board";

    /// <inheritdoc />
    public async Task<bool?> Find(string list, CancellationToken cancellation = default)
        => await script.InvokeAsync<string?>("localStorage.getItem", cancellation, Name(list)) is { } kept ? kept == board : null;

    /// <inheritdoc />
    public async Task Keep(string list, bool isBoard, CancellationToken cancellation = default)
        => await script.InvokeVoidAsync("localStorage.setItem", cancellation, Name(list), isBoard ? board : "list");

    private string Name(string list) => $"changes-view {list}";
}
