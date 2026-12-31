namespace Markwardt.Portal;

/// <summary>
/// Checks email addresses.
/// </summary>
internal static class EmailAddress
{
    /// <summary>Tells whether a text is one plain email address.</summary>
    public static bool IsValid(string text)
        => text.Length <= 254
            && !text.Any(character => char.IsControl(character) || char.IsWhiteSpace(character) || character is '<' or '>' or ',' or ';' or '"' or '(' or ')' or ':' or '\\')
            && text.Split('@') is [{ Length: > 0 }, { Length: > 0 }]
            && MailboxAddress.TryParse(text, out _);
}
