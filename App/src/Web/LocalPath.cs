namespace Markwardt.Portal;

/// <summary>
/// Keeps redirects on the same host.
/// </summary>
internal static class LocalPath
{
    /// <summary>Returns a path of this host, or <c>/</c> for anything else.</summary>
    public static string Of(string? path)
        => path is ['/', ..] && (path.Length == 1 || path[1] is not ('/' or '\\')) && !path.Any(char.IsControl) ? path : "/";
}
