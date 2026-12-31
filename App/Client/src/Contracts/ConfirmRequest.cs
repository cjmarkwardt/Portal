namespace Markwardt.Portal.Api;

/// <summary>
/// Confirming a new account through its mailed link.
/// </summary>
public sealed record ConfirmRequest
{
    /// <summary>Gets the token of the link.</summary>
    public required string Token { get; init; }

    /// <summary>Gets the password chosen at sign-up.</summary>
    public required string Password { get; init; }
}
