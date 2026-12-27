namespace Markwardt.Portal.Api;

/// <summary>
/// An administrator making an invite link.
/// </summary>
public sealed record NewInviteRequest
{
    /// <summary>Gets how many may join, or none for any number.</summary>
    public int? Uses { get; init; }

    /// <summary>Gets how many days it works, or none for no end.</summary>
    public int? Days { get; init; }

    /// <summary>Gets a value indicating whether the accounts wait for approval.</summary>
    public bool NeedsApproval { get; init; }
}
