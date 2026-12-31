namespace Markwardt.Portal;

/// <summary>
/// What someone signed in shows to be who they are, before something that takes more than a signed-in browser.
/// </summary>
internal sealed record Proof
{
    /// <summary>Gets the password given.</summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Gets whose passkey was used, once checked, in place of the password.</summary>
    public string? PasskeyOwner { get; init; }
}
