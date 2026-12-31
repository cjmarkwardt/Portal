namespace Markwardt.Portal;

/// <summary>
/// Matches a request path against the paths an app opens to anyone.
/// </summary>
internal static class PublicPaths
{
    /// <summary>Tells whether a path is one of the public ones.</summary>
    public static bool Matches(IReadOnlyList<string> patterns, string path)
    {
        // Anything that could be read as another path by the module behind counts as protected.
        if (path.Contains('\\') || path.Contains("//", StringComparison.Ordinal) || path.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            || path.Contains("%5c", StringComparison.OrdinalIgnoreCase) || path.Split('/').Any(part => part is "." or ".."))
        {
            return false;
        }

        return patterns.Any(pattern => pattern.EndsWith("/*", StringComparison.Ordinal)
            ? path.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase) || path.Equals(pattern[..^2], StringComparison.OrdinalIgnoreCase)
            : path.Equals(pattern, StringComparison.OrdinalIgnoreCase));
    }
}
