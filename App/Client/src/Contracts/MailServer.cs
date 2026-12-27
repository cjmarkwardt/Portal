namespace Markwardt.Portal.Api;

/// <summary>
/// The SMTP server mail is handed to. The password is only ever sent to the portal.
/// </summary>
public sealed record MailServer
{
    /// <summary>Gets the host.</summary>
    public required string Host { get; init; }

    /// <summary>Gets the port.</summary>
    public int Port { get; init; }

    /// <summary>Gets the encryption.</summary>
    public required string Security { get; init; }

    /// <summary>Gets the user name.</summary>
    public string User { get; init; } = string.Empty;

    /// <summary>Gets a new password.</summary>
    public string? Password { get; init; }

    /// <summary>Gets a value indicating whether one is saved.</summary>
    public bool HasPassword { get; init; }

    /// <summary>Gets the sender address.</summary>
    public required string From { get; init; }

    /// <summary>Gets the sender name.</summary>
    public string FromName { get; init; } = string.Empty;
}
