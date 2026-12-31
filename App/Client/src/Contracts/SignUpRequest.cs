namespace Markwardt.Portal.Api;

/// <summary>
/// Registering.
/// </summary>
public sealed record SignUpRequest
{
    /// <summary>Gets the display name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the password.</summary>
    public required string Password { get; init; }

    /// <summary>Gets the code of the invite link of a module that led here.</summary>
    public string? Invite { get; init; }
}
