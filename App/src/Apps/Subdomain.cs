namespace Markwardt.Portal;

/// <summary>
/// Checks subdomains.
/// </summary>
internal static partial class Subdomain
{
    /// <summary>Tells whether a text can be one label of a host name.</summary>
    public static bool IsValid(string name)
        => Label().IsMatch(name);

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\z")]
    private static partial Regex Label();
}
