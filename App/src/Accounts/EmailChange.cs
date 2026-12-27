namespace Markwardt.Portal;

/// <summary>
/// An address a user asked to move to and has yet to confirm.
/// </summary>
internal sealed record EmailChange(string UserId, string Email);
