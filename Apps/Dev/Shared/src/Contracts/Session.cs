namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What the web app needs to know first.
/// </summary>
public sealed record Session
{
    /// <summary>The viewer, or null for a visitor.</summary>
    public Me? User { get; init; }

    /// <summary>The portal's address.</summary>
    public required string PortalUrl { get; init; }

    /// <summary>Where a visitor goes to sign in.</summary>
    public required string SignInUrl { get; init; }

    /// <summary>The modules for the header.</summary>
    public IReadOnlyList<AppLink> Apps { get; init; } = [];

    /// <summary>Whether the viewer may create suites.</summary>
    public bool CanCreateSuites { get; init; } = false;

    /// <summary>Whether the viewer may change what is set for all of Dev.</summary>
    public bool CanManageDev { get; init; } = false;

    /// <summary>Whether the viewer may invite people who have no account yet.</summary>
    public bool CanInviteAccounts { get; init; } = false;

    /// <summary>The public key for browser push.</summary>
    public string? PushKey { get; init; }

    /// <summary>Whether text can be dictated.</summary>
    public bool DictationAvailable { get; init; } = false;

    /// <summary>How many notifications are unread.</summary>
    public int Unread { get; init; } = 0;

    /// <summary>Gets the lower role the user has taken on, if any.</summary>
    public AssumedRole? Assumed { get; init; }
}
