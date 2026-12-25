namespace Markwardt.Portal;

/// <summary>
/// A one-time pass that carries a sign-in from the portal to an app's host.
/// </summary>
internal sealed record AuthorizationCode(string UserId, string SessionId, string AppId, string State);
