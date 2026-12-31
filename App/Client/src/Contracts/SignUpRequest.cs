namespace Markwardt.Portal.Api;

/// <summary>
/// Making an account.
/// </summary>
public sealed record SignUpRequest
{
    /// <summary>Gets the display name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the password.</summary>
    public required string Password { get; init; }

    /// <summary>Gets the code of a module's invite.</summary>
    public string? Code { get; init; }
}
