namespace Markwardt.Portal;

/// <summary>
/// What holds for signing up, which anyone can.
/// </summary>
internal sealed record SignUpSettings
{
    /// <summary>Gets a value indicating whether an email address has to be confirmed.</summary>
    public bool ConfirmsEmail { get; init; } = true;

    /// <summary>Gets how much sign-up mail may be sent in a day, where nothing means any amount.</summary>
    public int MailLimit { get; init; } = 50;

    /// <summary>Gets how many accounts one IP address may make in a day, where nothing means any number.</summary>
    public int AddressLimit { get; init; } = 5;
}
