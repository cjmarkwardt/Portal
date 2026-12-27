namespace Markwardt.Portal.Api;

/// <summary>
/// Signing in.
/// </summary>
public sealed record SignInRequest
{
    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the password.</summary>
    public required string Password { get; init; }

    /// <summary>Gets where to go afterwards.</summary>
    public string? Return { get; init; }
}
