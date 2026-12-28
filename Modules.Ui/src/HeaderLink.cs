namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// A link of the header.
/// </summary>
/// <param name="Text">What it says.</param>
/// <param name="Url">Where it leads.</param>
public sealed record HeaderLink(string Text, string Url)
{
    /// <summary>Whether what it leads to is saved as a file rather than opened.</summary>
    public bool Download { get; init; } = false;
}
