namespace Markwardt.Portal;

/// <summary>
/// The SMTP server mail is handed to.
/// </summary>
internal sealed record MailSettings
{
    /// <summary>Gets the host of the server.</summary>
    public string Host { get; init; } = "smtp.resend.com";

    /// <summary>Gets the port of the server.</summary>
    public int Port { get; init; } = 587;

    /// <summary>Gets the user name, when the server wants one.</summary>
    public string User { get; init; } = "resend";

    /// <summary>Gets the password or API key.</summary>
    public string Password { get; init; } = string.Empty;

    /// <summary>Gets how the connection is encrypted: <c>auto</c>, <c>starttls</c>, <c>ssl</c> or <c>none</c>.</summary>
    public string Security { get; init; } = "starttls";

    /// <summary>Gets the sender address used when an app has none of its own.</summary>
    public string FromAddress { get; init; } = string.Empty;

    /// <summary>Gets the sender name of the portal's own mail.</summary>
    public string FromName { get; init; } = "Portal";
}
