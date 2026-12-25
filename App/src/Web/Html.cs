namespace Markwardt.Portal;

/// <summary>
/// A piece of HTML. Written as an interpolated string, every value placed in it is encoded unless it is HTML itself.
/// </summary>
internal readonly record struct Html
{
    private readonly string? value;

    private Html(string value)
        => this.value = value;

    /// <summary>Gets nothing.</summary>
    public static Html Empty => default;

    /// <summary>Gets the markup.</summary>
    public string Value => value ?? string.Empty;

    /// <summary>Builds HTML from an interpolated string.</summary>
    public static Html Of(HtmlHandler handler)
        => new(handler.ToString());

    /// <summary>Takes fixed markup of the portal's own as it is; never for anything a person or an app supplied.</summary>
    public static Html Trusted(string markup)
        => new(markup);

    /// <summary>Puts pieces one after another.</summary>
    public static Html Join(IEnumerable<Html> parts)
        => new(string.Concat(parts.Select(part => part.Value)));

    /// <inheritdoc />
    public override string ToString()
        => Value;
}
