namespace Markwardt.Portal;

/// <summary>
/// What each account has on screen now, as its open pages say every little while.
/// </summary>
internal interface IScreens
{
    /// <summary>Notes what a page shows, in place of what it said before.</summary>
    /// <param name="userId">Who looks.</param>
    /// <param name="tab">Which page of theirs.</param>
    /// <param name="module">The module whose address the page is at, empty for the portal's.</param>
    /// <param name="things">What it shows, of the module or the portal; nothing once it is out of sight.</param>
    void Show(string userId, string tab, string module, IReadOnlyCollection<string> things);

    /// <summary>Tells whether an account is looking at something.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="module">The module the thing is of, empty for the portal.</param>
    /// <param name="thing">The thing.</param>
    bool IsShown(string userId, string module, string thing);
}

/// <inheritdoc />
internal sealed class Screens(TimeProvider time) : IScreens
{
    private readonly TimeSpan lasting = TimeSpan.FromSeconds(45);

    private readonly int most = 20;

    private readonly Lock guard = new();

    private readonly Dictionary<string, Dictionary<string, (string Module, HashSet<string> Things, DateTimeOffset Until)>> users = [];

    /// <inheritdoc />
    public void Show(string userId, string tab, string module, IReadOnlyCollection<string> things)
    {
        DateTimeOffset now = time.GetUtcNow();
        lock (guard)
        {
            if (!users.TryGetValue(userId, out Dictionary<string, (string Module, HashSet<string> Things, DateTimeOffset Until)>? tabs))
            {
                users[userId] = tabs = [];
            }

            tabs.Remove(tab);
            foreach (string old in tabs.Where(entry => entry.Value.Until <= now).Select(entry => entry.Key).ToList())
            {
                tabs.Remove(old);
            }

            if (things.Count > 0)
            {
                if (tabs.Count >= most)
                {
                    tabs.Remove(tabs.MinBy(entry => entry.Value.Until).Key);
                }

                tabs[tab] = (module, [.. things], now + lasting);
            }

            if (tabs.Count == 0)
            {
                users.Remove(userId);
            }
        }
    }

    /// <inheritdoc />
    public bool IsShown(string userId, string module, string thing)
    {
        DateTimeOffset now = time.GetUtcNow();
        lock (guard)
        {
            return users.TryGetValue(userId, out Dictionary<string, (string Module, HashSet<string> Things, DateTimeOffset Until)>? tabs)
                && tabs.Values.Any(tab => tab.Until > now && (module.Length == 0 || tab.Module == module) && tab.Things.Contains(thing));
        }
    }
}
