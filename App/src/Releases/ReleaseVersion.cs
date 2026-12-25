namespace Markwardt.Portal;

/// <summary>
/// Checks and compares version tags.
/// </summary>
internal static partial class ReleaseVersion
{
    /// <summary>Tells whether a version can safely name a folder.</summary>
    public static bool IsSafe(string version)
        => Safe().IsMatch(version) && !version.Contains("..", StringComparison.Ordinal);

    /// <summary>Tells whether the latest version is one to offer over the installed one.</summary>
    public static bool IsNewer(string? latest, string installed)
    {
        if (latest is null || latest == installed)
        {
            return false;
        }

        return Parse(latest) is { } newest && Parse(installed) is { } current ? newest > current : true;
    }

    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z.+_-]{0,60}\z")]
    private static partial Regex Safe();

    private static Version? Parse(string version)
        => Version.TryParse(version.Split('-', '+')[0], out Version? parsed) ? parsed : null;
}
