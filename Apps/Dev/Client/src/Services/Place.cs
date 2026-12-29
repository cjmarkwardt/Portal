namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Where in Dev the viewer is, as the sidebar shows it.
/// </summary>
internal sealed record Place
{
    /// <summary>What the level is called.</summary>
    public required string Title { get; init; }

    /// <summary>The name of the icon of its kind.</summary>
    public string? Icon { get; init; }

    /// <summary>The level's own page.</summary>
    public required string Url { get; init; }

    /// <summary>The levels above, the outermost first.</summary>
    public IReadOnlyList<HeaderLink> Trail { get; init; } = [];

    /// <summary>What a page here goes up to: the level above, unless the page is itself a part of this one.</summary>
    public HeaderLink? Up
    {
        get => field ?? Trail.LastOrDefault();
        init;
    }

    /// <summary>What there is at this level.</summary>
    public IReadOnlyList<HeaderLink> Menu { get; init; } = [];

    /// <summary>
    /// What the level's page does not show itself on a desktop, for the menu in its corner, or null where the sidebar
    /// lists the menu there too.
    /// </summary>
    public IReadOnlyList<HeaderLink>? Corner { get; init; }

    /// <summary>The address of the entry of the menu that is shown, if any is.</summary>
    public string? Current { get; init; }

    /// <summary>The suite that a search from here searches, or null where there is none.</summary>
    public string? SuiteId { get; init; }

    /// <summary>The suite a page here is inside, whose help chat it offers, or null outside every suite.</summary>
    public string? HelpSuiteId { get; init; }
}
