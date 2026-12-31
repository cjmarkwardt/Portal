namespace Markwardt.Portal.Api;

/// <summary>
/// The settings of signing up.
/// </summary>
public sealed record SignUpView
{
    /// <summary>Gets a value indicating whether an email address has to be confirmed.</summary>
    public required bool ConfirmsEmail { get; init; }

    /// <summary>Gets how much sign-up mail may be sent in a day, where nothing means any amount.</summary>
    public required int MailLimit { get; init; }

    /// <summary>Gets how many accounts one IP address may make in a day, where nothing means any number.</summary>
    public required int AddressLimit { get; init; }
}
