namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Where in Dev the viewer is, as the page shows it.
/// </summary>
internal sealed record Place
{
    /// <summary>What the place is called.</summary>
    public required string Title { get; init; }

    /// <summary>Its own page.</summary>
    public required string Url { get; init; }

    /// <summary>The levels above, the outermost first. Inside a suite the first is the list of suites.</summary>
    public IReadOnlyList<HeaderLink> Trail { get; init; } = [];

    /// <summary>What a page here goes up to: the level above, unless the page is itself a part of this one.</summary>
    public HeaderLink? Up
    {
        get => field ?? Trail.LastOrDefault();
        init;
    }

    /// <summary>What the page does not show itself, for the menu in its corner.</summary>
    public IReadOnlyList<HeaderLink> Menu { get; init; } = [];

    /// <summary>The suite that a search from here searches, or null where there is none.</summary>
    public string? SuiteId { get; init; }

    /// <summary>The suite a page here is inside, whose help chat it offers, or null outside every suite.</summary>
    public string? HelpSuiteId { get; init; }
}
