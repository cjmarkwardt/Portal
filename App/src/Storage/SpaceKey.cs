namespace Markwardt.Portal;

/// <summary>
/// What a Space can be given to: a data group of the portal or a module, or one item of it.
/// </summary>
/// <param name="App">The module, or the portal's own name.</param>
/// <param name="Group">The data group.</param>
/// <param name="Item">The item, or empty for the group as a whole.</param>
internal sealed record SpaceKey(string App, string Group, string Item = "");
