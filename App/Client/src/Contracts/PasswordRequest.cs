namespace Markwardt.Portal.Api;

/// <summary>
/// A password that confirms something.
/// </summary>
public sealed record PasswordRequest
{
    /// <summary>Gets the password.</summary>
    public required string Password { get; init; }
}
