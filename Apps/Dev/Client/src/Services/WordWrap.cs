namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Whether long lines of the files and diffs shown are wrapped, which holds for all of them and is kept in the browser.
/// </summary>
internal interface IWordWrap
{
    /// <summary>Raised when it was switched.</summary>
    event Action? Changed;

    /// <summary>Gets a value indicating whether long lines are wrapped.</summary>
    bool IsOn { get; }

    /// <summary>Applies what was last chosen.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    Task Load(CancellationToken cancellation = default);

    /// <summary>Turns it on or off.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    Task Toggle(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="choices">Keeps the choice.</param>
/// <param name="script">The browser, whose page is marked where lines are not wrapped.</param>
internal sealed class WordWrap(IViewChoices choices, IJSRuntime script) : IWordWrap
{
    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public bool IsOn { get; private set; } = true;

    /// <inheritdoc />
    public async Task Load(CancellationToken cancellation = default)
        => await Apply(await choices.FindWrap(cancellation), cancellation);

    /// <inheritdoc />
    public async Task Toggle(CancellationToken cancellation = default)
    {
        await choices.KeepWrap(!IsOn, cancellation);
        await Apply(!IsOn, cancellation);
    }

    private async Task Apply(bool wraps, CancellationToken cancellation = default)
    {
        IsOn = wraps;
        await script.InvokeVoidAsync("document.documentElement.classList.toggle", cancellation, "no-wrap", !wraps);
        Changed?.Invoke();
    }
}
