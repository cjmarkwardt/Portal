namespace Markwardt.Portal.Modules.Ui;

/// <summary>
/// Who is looking, as the portal tells every page on its own host and on a module's.
/// </summary>
internal sealed record AccountData
{
    /// <summary>Gets a value indicating whether someone is logged in.</summary>
    public bool SignedIn { get; init; }

    /// <summary>Gets the identifier of the account.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the display name, which may be empty.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the email address.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets how many notices are unread.</summary>
    public int Notices { get; init; }

    /// <summary>Gets how many messages are unread.</summary>
    public int Messages { get; init; }

    /// <summary>Gets a value indicating whether Admin is for whoever looks.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>Gets a value indicating whether this is the local port, where nobody logs in.</summary>
    public bool IsLocal { get; init; }

    /// <summary>Gets a value indicating whether the portal is in maintenance, when nobody registers.</summary>
    public bool InMaintenance { get; init; }
}
