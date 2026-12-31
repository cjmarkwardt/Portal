namespace Markwardt.Portal;

/// <summary>
/// What the account menu of any page shows.
/// </summary>
internal sealed record PortalMeView
{
    /// <summary>Gets a value indicating whether someone is signed in.</summary>
    public bool SignedIn { get; init; }

    /// <summary>Gets the identifier of the account.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the display name, which may be empty.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the email address, which only its owner is told.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets a value indicating whether the account is asked for a name.</summary>
    public bool NeedsName { get; init; }

    /// <summary>Gets how many messages are unread.</summary>
    public int Messages { get; init; }

    /// <summary>Gets the address of the portal.</summary>
    public required string PortalUrl { get; init; }

    /// <summary>Gets where the account is looked after.</summary>
    public string? AccountUrl { get; init; }

    /// <summary>Gets where messages are.</summary>
    public string? MessagesUrl { get; init; }

    /// <summary>Gets where one signs out.</summary>
    public string? SignOutUrl { get; init; }

    /// <summary>Gets where a visitor signs in, which takes the page to come back to as <c>return</c>.</summary>
    public string? SignInUrl { get; init; }
}
