namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Keeps secrets out of what is shown.
/// </summary>
internal static class Secrets
{
    extension(string text)
    {
        /// <summary>This text with the values of secrets replaced.</summary>
        /// <param name="secrets">The secrets.</param>
        /// <returns>The text.</returns>
        public string Masked(IReadOnlyDictionary<string, string> secrets)
            => secrets.Values.Where(value => value.Length >= 4).Aggregate(text, (current, value) => current.Replace(value, "***", StringComparison.Ordinal));
    }
}
