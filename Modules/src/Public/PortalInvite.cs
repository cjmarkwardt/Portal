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

    /// <summary>Gets a value indicating whether accounts made with it wait for approval.</summary>
    public bool NeedsApproval { get; init; }

    /// <summary>Gets a value indicating whether people without an account can make one with it.</summary>
    public bool AllowsSignUp { get; init; }

    /// <summary>Gets the users who joined by it and can sign in: an account waiting for approval is not yet listed.</summary>
    public IReadOnlyList<string> Joined { get; init; } = [];
}
