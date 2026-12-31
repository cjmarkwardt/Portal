namespace Markwardt.Portal.Api;

/// <summary>
/// What an invite link leads to.
/// </summary>
public sealed record InviteCheck
{
    /// <summary>Gets the name of the module.</summary>
    public string? Module { get; init; }
}
