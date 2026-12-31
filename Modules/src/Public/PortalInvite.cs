namespace Markwardt.Portal.Modules;

/// <summary>
/// An invite link of a module.
/// </summary>
public sealed record PortalInvite
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the link to pass on.</summary>
    public required string Url { get; init; }

    /// <summary>Gets how many more may join, or <see langword="null" /> for any number.</summary>
    public int? UsesLeft { get; init; }

    /// <summary>Gets when it stops working.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Gets what the invite was made with. Anyone can sign up, so it limits nothing.</summary>
    public bool AllowsSignUp { get; init; }

    /// <summary>Gets the users who joined by it and can sign in: an account not yet confirmed is not listed.</summary>
    public IReadOnlyList<string> Joined { get; init; } = [];
}
