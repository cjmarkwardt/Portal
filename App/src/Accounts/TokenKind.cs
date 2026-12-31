namespace Markwardt.Portal;

/// <summary>
/// What a link does.
/// </summary>
internal enum TokenKind
{
    /// <summary>Sets a new password.</summary>
    Password,

    /// <summary>Confirms the address of a new account, with the password chosen for it.</summary>
    Confirm,
}
