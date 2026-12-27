namespace AppClient;

/// <summary>
/// What the home page shows.
/// </summary>
/// <param name="Email">The signed-in user's address.</param>
/// <param name="PortalUrl">The address of the portal.</param>
/// <param name="Apps">The modules the user can open.</param>
public sealed record Home(string Email, string? PortalUrl, IReadOnlyList<HeaderLink> Apps);
