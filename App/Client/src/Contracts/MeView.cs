namespace Markwardt.Portal.Api;

/// <summary>
/// Who is looking, and what every page needs.
/// </summary>
public sealed record MeView
{
    /// <summary>Gets a value indicating whether someone is signed in.</summary>
    public bool SignedIn { get; init; }

    /// <summary>Gets a value indicating whether this is local administration.</summary>
    public bool Local { get; init; }

    /// <summary>Gets the identifier of the account.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets the email.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>Gets the display name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets a value indicating whether the account has no name of its own and is asked for one.</summary>
    public bool NeedsName { get; init; }

    /// <summary>Gets a value indicating whether the account is verified.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether it is an administrator.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>Gets the names of the roles.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>Gets how many accounts wait for an administrator to confirm them, while no mail can.</summary>
    public int Waiting { get; init; }

    /// <summary>Gets how many reported messages an administrator has to settle.</summary>
    public int Reports { get; init; }

    /// <summary>Gets a value indicating whether an update of the portal waits.</summary>
    public bool UpdateWaiting { get; init; }

    /// <summary>Gets the shortest password.</summary>
    public int MinimumPassword { get; init; }

    /// <summary>Gets a value indicating whether the portal is in maintenance.</summary>
    public bool InMaintenance { get; init; }

    /// <summary>Gets a value indicating whether storage or backups need an administrator.</summary>
    public bool StorageWarning { get; init; }

    /// <summary>Gets the name of the module whose address this is.</summary>
    public string? Module { get; init; }

    /// <summary>Gets a value indicating whether the viewer may open the module whose address this is; true at the portal's own.</summary>
    public bool MayOpen { get; init; } = true;
}
