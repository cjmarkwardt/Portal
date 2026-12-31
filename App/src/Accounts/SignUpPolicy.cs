namespace Markwardt.Portal;

/// <summary>
/// The settings of registering, and counting against its daily limits. The counts are kept in memory alone, addresses
/// as keyed hashes.
/// </summary>
internal interface ISignUpPolicy
{
    /// <summary>Reads the settings.</summary>
    Task<SignUpSettings> Settings(CancellationToken cancellation = default);

    /// <summary>Changes the settings.</summary>
    Task Configure(SignUpSettings changed, CancellationToken cancellation = default);

    /// <summary>Counts a sign-up against the limits.</summary>
    /// <param name="address">Where it comes from.</param>
    /// <param name="mails">Whether it may send a mail.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Once counted.</returns>
    /// <exception cref="PortalException">A limit is reached.</exception>
    Task Count(string address, bool mails, CancellationToken cancellation = default);

    /// <summary>Counts a change of address an account asks for, which sends mail, and tells whether it may.</summary>
    bool AllowsAddressChange(string userId);
}

/// <inheritdoc />
internal sealed class SignUpPolicy(ISettingsStore settings, IPortalAddresses addresses, TimeProvider time) : ISignUpPolicy
{
    private readonly string confirmSetting = "signup.confirm";

    private readonly string mailSetting = "signup.mail_limit";

    private readonly string addressSetting = "signup.address_limit";

    private readonly TimeSpan day = TimeSpan.FromDays(1);

    private readonly int addressChanges = 5;

    private readonly Lock counting = new();

    private readonly Dictionary<string, List<DateTimeOffset>> counts = [];

    /// <inheritdoc />
    public async Task<SignUpSettings> Settings(CancellationToken cancellation = default)
    {
        SignUpSettings standard = new();
        return new SignUpSettings
        {
            ConfirmsEmail = await settings.Get(confirmSetting, cancellation) != "off",
            MailLimit = int.TryParse(await settings.Get(mailSetting, cancellation), CultureInfo.InvariantCulture, out int mail) ? mail : standard.MailLimit,
            AddressLimit = int.TryParse(await settings.Get(addressSetting, cancellation), CultureInfo.InvariantCulture, out int address) ? address : standard.AddressLimit,
        };
    }

    /// <inheritdoc />
    public async Task Configure(SignUpSettings changed, CancellationToken cancellation = default)
    {
        if (changed.MailLimit is < 0 or > 1_000_000 || changed.AddressLimit is < 0 or > 1_000_000)
        {
            throw new PortalException("A limit is a number of up to a million.");
        }

        await settings.Set(confirmSetting, changed.ConfirmsEmail ? null : "off", cancellation);
        await settings.Set(mailSetting, changed.MailLimit.ToString(CultureInfo.InvariantCulture), cancellation);
        await settings.Set(addressSetting, changed.AddressLimit.ToString(CultureInfo.InvariantCulture), cancellation);
    }

    /// <inheritdoc />
    public async Task Count(string address, bool mails, CancellationToken cancellation = default)
    {
        SignUpSettings current = await Settings(cancellation);
        string from = $"address:{(IPAddress.TryParse(address, out IPAddress? parsed) ? addresses.Hash(parsed) : "unknown")}";
        lock (counting)
        {
            Prune();
            if (current.AddressLimit > 0 && Counted(from) >= current.AddressLimit)
            {
                throw new PortalException("Too many accounts from your network today. Try again tomorrow.");
            }

            if (mails && current.MailLimit > 0 && Counted("mail") >= current.MailLimit)
            {
                throw new PortalException("Too many registrations today. Try again later.");
            }

            Add(from);
            if (mails)
            {
                Add("mail");
            }
        }
    }

    /// <inheritdoc />
    public bool AllowsAddressChange(string userId)
    {
        lock (counting)
        {
            Prune();
            string key = $"change:{userId}";
            if (Counted(key) >= addressChanges)
            {
                return false;
            }

            Add(key);
            return true;
        }
    }

    private int Counted(string key)
        => counts.TryGetValue(key, out List<DateTimeOffset>? times) ? times.Count : 0;

    private void Add(string key)
    {
        if (!counts.TryGetValue(key, out List<DateTimeOffset>? times))
        {
            counts[key] = times = [];
        }

        times.Add(time.GetUtcNow());
    }

    private void Prune()
    {
        DateTimeOffset before = time.GetUtcNow() - day;
        foreach ((string key, List<DateTimeOffset> times) in counts.ToList())
        {
            times.RemoveAll(at => at <= before);
            if (times.Count == 0)
            {
                counts.Remove(key);
            }
        }
    }
}
