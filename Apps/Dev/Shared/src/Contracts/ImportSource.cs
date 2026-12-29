namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A git repository a new product's files are taken from. The product keeps nothing of it.
/// </summary>
public sealed record ImportSource
{
    /// <summary>Its https address.</summary>
    public required string Url { get; init; }

    /// <summary>The branch, or empty for the repository's default.</summary>
    public string Branch { get; init; } = "";

    /// <summary>The user name the token goes with, or empty.</summary>
    public string UserName { get; init; } = "";

    /// <summary>The access token, or empty for a repository anyone may read.</summary>
    public string Token { get; init; } = "";
}
