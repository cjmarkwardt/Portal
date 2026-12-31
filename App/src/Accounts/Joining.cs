namespace Markwardt.Portal;

/// <summary>
/// What came of signing up.
/// </summary>
internal sealed record Joining
{
    /// <summary>Gets the account to sign in at once, where addresses are not confirmed.</summary>
    public User? User { get; init; }

    /// <summary>Gets a value indicating whether a confirming link is mailed, and otherwise an administrator confirms.</summary>
    public bool IsMailed { get; init; }

    /// <summary>Gets the invite the account joined by.</summary>
    public Invite? Invite { get; init; }
}
