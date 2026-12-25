namespace Markwardt.Portal;

/// <summary>
/// Builds <see cref="Html" /> from an interpolated string.
/// </summary>
[InterpolatedStringHandler]
internal readonly struct HtmlHandler
{
    private readonly StringBuilder builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="HtmlHandler" /> struct.
    /// </summary>
    /// <param name="literalLength">The length of the fixed parts.</param>
    /// <param name="formattedCount">The number of values.</param>
    public HtmlHandler(int literalLength, int formattedCount)
        => builder = new StringBuilder(literalLength + (formattedCount * 16));

    /// <summary>Appends a fixed part, which is markup.</summary>
    public void AppendLiteral(string literal)
        => builder.Append(literal);

    /// <summary>Appends a value, encoded unless it is HTML.</summary>
    public void AppendFormatted<T>(T value)
    {
        switch (value)
        {
            case Html html:
                builder.Append(html.Value);
                break;
            case IEnumerable<Html> parts:
                builder.Append(Html.Join(parts).Value);
                break;
            default:
                builder.Append(HtmlEncoder.Default.Encode(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty));
                break;
        }
    }

    /// <inheritdoc />
    public override string ToString()
        => builder.ToString();
}
