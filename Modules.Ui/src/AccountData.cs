namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// Who is looking, as the portal tells every page on its own host and on a module's.
/// </summary>
internal sealed record AccountData
{
    /// <summary>Gets a value indicating whether someone is signed in.</summary>
    public bool SignedIn { get; init; }

    /// <summary>Gets the identifier of the account.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the display name, which may be empty.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the email address.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets how many messages are unread.</summary>
    public int Messages { get; init; }

    /// <summary>Gets the address of the portal.</summary>
    public string? PortalUrl { get; init; }

    /// <summary>Gets where the account is looked after.</summary>
    public string? AccountUrl { get; init; }

    /// <summary>Gets where messages are.</summary>
    public string? MessagesUrl { get; init; }

    /// <summary>Gets where one signs out.</summary>
    public string? SignOutUrl { get; init; }

    /// <summary>Gets where a visitor signs in.</summary>
    public string? SignInUrl { get; init; }
}
