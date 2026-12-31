namespace Markwardt.Portal;

/// <summary>
/// What a mailed code does.
/// </summary>
internal enum CodePurpose
{
    /// <summary>Finishes making an account.</summary>
    Register,

    /// <summary>Sets a new password for one who forgot theirs.</summary>
    Password,

    /// <summary>Moves an account to a new address.</summary>
    Email,
}
