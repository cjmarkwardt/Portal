namespace Markwardt.Portal.Api;

/// <summary>
/// An invite link.
/// </summary>
public sealed record InviteRow
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the link.</summary>
    public required string Url { get; init; }

    /// <summary>Gets the module that made it.</summary>
    public string? Module { get; init; }

    /// <summary>Gets how many more may join, or none for any number.</summary>
    public int? UsesLeft { get; init; }

    /// <summary>Gets when it stops working.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Gets a value indicating whether accounts made with it wait for approval.</summary>
    public bool NeedsApproval { get; init; }

    /// <summary>Gets a value indicating whether accounts can be made with it.</summary>
    public bool AllowsSignUp { get; init; }

    /// <summary>Gets who joined by it.</summary>
    public IReadOnlyList<string> Joined { get; init; } = [];
}
