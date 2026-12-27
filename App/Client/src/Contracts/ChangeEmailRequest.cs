namespace Markwardt.Portal.Api;

/// <summary>
/// Asking to move to another address.
/// </summary>
public sealed record ChangeEmailRequest
{
    /// <summary>Gets the new address.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the password.</summary>
    public required string Password { get; init; }
}
