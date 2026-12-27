namespace Markwardt.Portal.Dev;

/// <summary>The identifiers of the built-in roles.</summary>
internal static class Roles
{
    /// <summary>Visitors without an account.</summary>
    public static readonly string Anyone = "anyone";

    /// <summary>Any account.</summary>
    public static readonly string SignedIn = "signed-in";

    /// <summary>Owners.</summary>
    public static readonly string Owner = "owner";

    /// <summary>The key of a cell.</summary>
    /// <param name="roleId">The column.</param>
    /// <param name="key">The row.</param>
    /// <returns>Both joined by a bar.</returns>
    public static string Cell(string roleId, string key)
        => $"{roleId}|{key}";
}
