namespace Markwardt.Portal.Api;

/// <summary>
/// The Privacy or Terms page.
/// </summary>
public sealed record LegalView
{
    /// <summary>Gets the text: paragraphs apart by an empty line, headings starting with two number signs.</summary>
    public required string Text { get; init; }

    /// <summary>Gets the contact address, when one is set.</summary>
    public string? Contact { get; init; }
}
