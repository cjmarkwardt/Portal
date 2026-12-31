namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// The dialogs the portal shows over any page, which the query of an address asks for.
/// </summary>
public static class PortalDialog
{
    /// <summary>Gets the names of what a query says of a dialog, the dialog's own name first.</summary>
    public static IReadOnlyList<string> Query { get; } = ["dialog", "to", "at", "code", "token", "step"];

    /// <summary>Gets what a history entry carries when a dialog was opened by going to it, so that going back closes the dialog.</summary>
    public static string Entry { get; } = "dialog";

    /// <summary>Reads what an address says of a dialog.</summary>
    /// <param name="address">The address, whole or from its path on.</param>
    /// <returns>Its values by the names in <see cref="Query" />; empty values are left out.</returns>
    public static IReadOnlyDictionary<string, string> Read(string address)
    {
        int start = address.IndexOf('?', StringComparison.Ordinal);
        string query = start < 0 ? string.Empty : address[(start + 1)..].Split('#')[0];
        Dictionary<string, string> found = [];
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=', 2);
            string key = Uri.UnescapeDataString(parts[0]);
            if (parts.Length == 2 && parts[1].Length > 0 && Query.Contains(key))
            {
                found.TryAdd(key, Uri.UnescapeDataString(parts[1].Replace('+', ' ')));
            }
        }

        return found;
    }

    // Not an extension block: the compiler reports false nullability errors for its params in expanded form.

    /// <summary>Gets the address of the page shown with a dialog over it, or without one.</summary>
    /// <param name="navigation">The address bar.</param>
    /// <param name="name">The dialog, or <see langword="null" /> for none.</param>
    /// <param name="values">What is said of it, by the names in <see cref="Query" />.</param>
    /// <returns>The address. What the page's own query says stays.</returns>
    public static string DialogAddress(this NavigationManager navigation, string? name, params (string Key, string? Value)[] values)
    {
        Dictionary<string, object?> query = Query.ToDictionary(key => key, object? (_) => null);
        query[Query[0]] = name;
        foreach ((string key, string? value) in values)
        {
            query[key] = value;
        }

        return navigation.GetUriWithQueryParameters(query);
    }

    /// <summary>Goes to another dialog, or another part of one, in the place of the one shown.</summary>
    /// <param name="navigation">The address bar.</param>
    /// <param name="name">The dialog.</param>
    /// <param name="values">What is said of it, by the names in <see cref="Query" />.</param>
    public static void SwitchDialog(this NavigationManager navigation, string name, params (string Key, string? Value)[] values)
        => navigation.NavigateTo(navigation.DialogAddress(name, values), new NavigationOptions { ReplaceHistoryEntry = true, HistoryEntryState = navigation.HistoryEntryState });
}
