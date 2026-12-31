namespace Markwardt.Portal;

/// <summary>
/// What came of signing up.
/// </summary>
internal sealed record Joining
{
    /// <summary>Gets the account to sign in at once, where addresses are not confirmed.</summary>
    public User? User { get; init; }

    /// <summary>Gets a value indicating whether a code is mailed, and otherwise an administrator confirms.</summary>
    public bool IsMailed { get; init; }

    /// <summary>Gets the secret the browser keeps to enter the code with.</summary>
    public string? Secret { get; init; }

    /// <summary>Gets the account an administrator now has to approve.</summary>
    public User? Waiting { get; init; }

    /// <summary>Gets the invite the account joined by.</summary>
    public Invite? Invite { get; init; }
}
