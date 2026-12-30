namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Makes URL IDs out of names.
/// </summary>
internal static class Slugs
{
    extension(string name)
    {
        /// <summary>The URL ID a name suggests: its letters and digits in lowercase, with hyphens between the words.</summary>
        /// <returns>The URL ID, which is empty where the name has no letter or digit that can be in one.</returns>
        public string ToUrlId()
        {
            // Taken apart, an accented letter is the letter and then its accent, which alone is dropped.
            string plain = new([.. name.Normalize(NormalizationForm.FormD)
                .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark && character is not ('\'' or '\u2019'))]);
            string words = Regex.Replace(plain.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            return words.Length > 40 ? words[..40].TrimEnd('-') : words;
        }
    }
}
