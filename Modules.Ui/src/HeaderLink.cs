namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// A link of the frame.
/// </summary>
/// <param name="Text">What it says.</param>
/// <param name="Url">Where it leads.</param>
public sealed record HeaderLink(string Text, string Url)
{
    /// <summary>Whether what it leads to is saved as a file rather than opened.</summary>
    public bool Download { get; init; } = false;

    /// <summary>The name of the <see cref="Ui.Icon" /> beside it, which also stands for it where there is no room for text.</summary>
    public string? Icon { get; init; }

    /// <summary>Not shown: the account menu is one flat list. Kept so that modules built against it still compile.</summary>
    [Obsolete("The account menu is one flat list, so this is not shown.")]
    public string? Group { get; init; }

    /// <summary>How many there are of what it leads to, or null to say nothing.</summary>
    public int? Count { get; init; }
}
