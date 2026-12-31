namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// What the page has on screen, which the portal then sends no notice of and marks as read.
/// </summary>
public interface IPortalScreen
{
    /// <summary>Raised when what is on screen changed.</summary>
    event Action? Changed;

    /// <summary>Gets what is on screen.</summary>
    IReadOnlyCollection<string> Things { get; }

    /// <summary>Says that something is on screen.</summary>
    /// <param name="things">What, as the notices about them name it.</param>
    /// <returns>What to dispose once it is no longer shown.</returns>
    IDisposable Show(params IEnumerable<string> things);
}

/// <inheritdoc />
public sealed class PortalScreen : IPortalScreen
{
    private readonly List<List<string>> shown = [];

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Things => [.. shown.SelectMany(things => things).Distinct()];

    /// <inheritdoc />
    public IDisposable Show(params IEnumerable<string> things)
    {
        List<string> added = [.. things];
        shown.Add(added);
        Changed?.Invoke();
        return new Shown(this, added);
    }

    private sealed class Shown(PortalScreen screen, List<string> things) : IDisposable
    {
        public void Dispose()
        {
            int at = screen.shown.FindIndex(list => ReferenceEquals(list, things));
            if (at >= 0)
            {
                screen.shown.RemoveAt(at);
                screen.Changed?.Invoke();
            }
        }
    }
}
