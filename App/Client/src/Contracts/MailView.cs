namespace Markwardt.Portal.Api;

/// <summary>
/// The mail server and what was sent.
/// </summary>
public sealed record MailView
{
    /// <summary>Gets the settings of the server.</summary>
    public required MailServer Server { get; init; }

    /// <summary>Gets a value indicating whether settings were saved.</summary>
    public bool IsSetUp { get; init; }

    /// <summary>Gets the newest messages.</summary>
    public required IReadOnlyList<MailRow> Recent { get; init; }
}
