namespace Markwardt.Portal.Sample.Client;

/// <summary>
/// What the home page shows.
/// </summary>
/// <param name="Greeting">The greeting setting.</param>
/// <param name="Email">The signed-in user's address, or null for a visitor.</param>
/// <param name="HasKey">Whether the secret setting is filled in.</param>
/// <param name="CanReport">Whether the user may see reports.</param>
/// <param name="PortalUrl">The address of the portal.</param>
/// <param name="Apps">The modules the user can open.</param>
public sealed record Home(string Greeting, string? Email, bool HasKey, bool CanReport, string? PortalUrl, IReadOnlyList<HeaderLink> Apps);
