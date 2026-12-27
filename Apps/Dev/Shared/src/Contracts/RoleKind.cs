namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What sort of role a column is.
/// </summary>
public enum RoleKind
{
    /// <summary>Visitors without an account.</summary>
    Anyone,

    /// <summary>Any account.</summary>
    SignedIn,

    /// <summary>A role of the ladder added by owners.</summary>
    Normal,

    /// <summary>Owners.</summary>
    Owner,

    /// <summary>A side role.</summary>
    Side
}
