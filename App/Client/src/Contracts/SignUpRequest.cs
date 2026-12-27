namespace Markwardt.Portal.Api;

/// <summary>
/// Making an account, by itself or with an invite.
/// </summary>
public sealed record SignUpRequest
{
    /// <summary>Gets the name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the password, where it is chosen right away.</summary>
    public string? Password { get; init; }

    /// <summary>Gets the code of the invite.</summary>
    public string? Code { get; init; }
}
