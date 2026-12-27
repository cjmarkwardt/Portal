namespace Markwardt.Portal.Api;

/// <summary>
/// What an invite link offers whoever follows it.
/// </summary>
public sealed record InviteCheck
{
    /// <summary>Gets the name of the module it leads to.</summary>
    public string? Module { get; init; }

    /// <summary>Gets a value indicating whether an account can be made with it.</summary>
    public bool AllowsSignUp { get; init; }

    /// <summary>Gets a value indicating whether such an account waits for approval.</summary>
    public bool NeedsApproval { get; init; }

    /// <summary>Gets a value indicating whether the password is chosen right away.</summary>
    public bool AsksPassword { get; init; }
}
