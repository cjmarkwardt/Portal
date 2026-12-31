namespace Markwardt.Portal;

/// <summary>
/// Checks the display names people give themselves, and says which count as the same.
/// </summary>
internal static class PersonName
{
    // Characters that show as nothing although they count as letters or marks, which would let two names look alike.
    private static readonly int[] invisible = [0x034F, 0x115F, 0x1160, 0x17B4, 0x17B5, 0x180B, 0x180C, 0x180D, 0x180F, 0x2800, 0x3164, 0xFFA0];

    /// <summary>Returns the name as it is kept, which may be empty.</summary>
    /// <exception cref="PortalException">It is too long, more than one line or holds characters that do not show.</exception>
    public static string Of(string? name)
    {
        PortalException refused = new("A name is one line of up to 80 visible characters.");
        string text = (name ?? string.Empty).Trim();
        if (text.Length > 200)
        {
            throw refused;
        }

        try
        {
            text = text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            throw refused;
        }

        StringBuilder kept = new();
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                || invisible.Contains(rune.Value))
            {
                throw refused;
            }

            if (!Rune.IsWhiteSpace(rune))
            {
                kept.Append(rune.ToString());
            }
            else if (kept.Length > 0 && kept[^1] != ' ')
            {
                kept.Append(' ');
            }
        }

        string result = kept.ToString().Trim();
        return result.Length <= 80 ? result : throw refused;
    }

    /// <summary>Returns the name, which there has to be.</summary>
    /// <exception cref="PortalException">There is none, or it may not be used.</exception>
    public static string Required(string? name)
        => Of(name) is { Length: > 0 } given ? given : throw new PortalException("Enter a name.");

    /// <summary>Returns what two names share when they count as the same: their letter case and forms of a character set aside.</summary>
    public static string Key(string name)
    {
        StringBuilder key = new();
        foreach (Rune rune in name.Trim().Normalize(NormalizationForm.FormKC).EnumerateRunes())
        {
            // Variation selectors change how a character is drawn at most.
            if (rune.Value is not (>= 0xFE00 and <= 0xFE0F) and not (>= 0xE0100 and <= 0xE01EF))
            {
                key.Append(Rune.ToUpperInvariant(rune).ToString());
            }
        }

        return key.ToString();
    }
}
