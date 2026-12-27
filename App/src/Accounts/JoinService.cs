namespace Markwardt.Portal;

/// <summary>
/// How people make their own accounts: by signing up, where an administrator allows it, or by an invite link.
/// </summary>
internal interface IJoinService
{
    /// <summary>Gets whether anyone may sign up and whether such accounts wait for approval.</summary>
    Task<SignUpSettings> Settings(CancellationToken cancellation = default);

    /// <summary>Changes who may sign up.</summary>
    Task Configure(SignUpSettings changed, CancellationToken cancellation = default);

    /// <summary>Makes an account for a visitor, who is mailed a link to choose its password.</summary>
    Task SignUp(string name, string email, string address, CancellationToken cancellation = default);

    /// <summary>
    /// Makes an account for a visitor with an invite link. With mail set up the password is chosen through a mailed
    /// link; without it, it is given here.
    /// </summary>
    /// <returns>Whether a link was mailed, and otherwise the account that was made.</returns>
    Task<Joining> SignUpByInvite(string code, string name, string email, string? password, string address, CancellationToken cancellation = default);

    /// <summary>Deletes the accounts that visitors started and never confirmed, and gives their invite uses back.</summary>
    Task Cleanup(CancellationToken cancellation = default);
}

/// <summary>
/// Who may make their own account.
/// </summary>
internal sealed record SignUpSettings
{
    /// <summary>Gets a value indicating whether anyone may sign up.</summary>
    public required bool IsOpen { get; init; }

    /// <summary>Gets a value indicating whether those accounts wait for approval.</summary>
    public required bool NeedsApproval { get; init; }
}

/// <summary>
/// What came of signing up by invite.
/// </summary>
internal sealed record Joining
{
    /// <summary>Gets a value indicating whether the rest happens through a mailed link.</summary>
    public required bool IsMailed { get; init; }

    /// <summary>Gets the account that was made right away.</summary>
    public User? User { get; init; }

    /// <summary>Gets the invite that was used.</summary>
    public required Invite Invite { get; init; }
}

/// <inheritdoc />
internal sealed class JoinService(
    IUserStore users,
    IAccountService accounts,
    IInviteService invites,
    IInviteStore members,
    IAccountGate gate,
    IPasswords passwords,
    ILoginThrottle throttle,
    IMailService mail,
    ISettingsStore settings,
    TimeProvider time,
    PortalConfig config) : IJoinService
{
    private readonly string openSetting = "signup.enabled";
    private readonly string approvalSetting = "signup.approval";
    private readonly TimeSpan unconfirmedLifetime = TimeSpan.FromDays(2);

    /// <inheritdoc />
    public async Task<SignUpSettings> Settings(CancellationToken cancellation = default)
        => new()
        {
            IsOpen = await settings.Get(openSetting, cancellation) == "on" && await mail.Settings(cancellation) is not null,
            NeedsApproval = await settings.Get(approvalSetting, cancellation) == "on",
        };

    /// <inheritdoc />
    public async Task Configure(SignUpSettings changed, CancellationToken cancellation = default)
    {
        if (changed.IsOpen && await mail.Settings(cancellation) is null)
        {
            throw new PortalException("Set up mail first: sign-up confirms each address.");
        }

        await settings.Set(openSetting, changed.IsOpen ? "on" : null, cancellation);
        await settings.Set(approvalSetting, changed.NeedsApproval ? "on" : null, cancellation);
    }

    /// <inheritdoc />
    public async Task SignUp(string name, string email, string address, CancellationToken cancellation = default)
    {
        SignUpSettings current = await Settings(cancellation);
        if (!current.IsOpen)
        {
            throw new PortalException("Sign-up is off.");
        }

        User asked = Asked(name, email, address, current.NeedsApproval);
        await ByMail(asked, null, cancellation);
    }

    /// <inheritdoc />
    public async Task<Joining> SignUpByInvite(string code, string name, string email, string? password, string address, CancellationToken cancellation = default)
    {
        Invite invite = await invites.Find(code, cancellation) is { AllowsSignUp: true } found ? found : throw Gone();
        User asked = Asked(name, email, address, invite.NeedsApproval);
        if (await mail.Settings(cancellation) is not null)
        {
            await ByMail(asked, invite, cancellation);
            return new Joining { IsMailed = true, Invite = invite };
        }

        if (passwords.Problem(password ?? string.Empty) is { } problem)
        {
            throw new PortalException(problem);
        }

        User created = asked with { PasswordHash = passwords.Hash(password!), IsUnconfirmed = false, IsDisabled = asked.IsPending };
        using (await gate.Enter(cancellation))
        {
            // Only whoever holds an invite gets this far, so saying that the address is taken tells strangers nothing.
            if (await users.FindByEmail(created.Email, cancellation) is not null)
            {
                throw new PortalException("There is already an account with this email. Sign in instead.");
            }

            await Add(created, invite, cancellation);
        }

        return new Joining { IsMailed = false, Invite = invite, User = created };
    }

    /// <inheritdoc />
    public async Task Cleanup(CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        foreach (string abandoned in await users.Abandoned(time.GetUtcNow() - unconfirmedLifetime, cancellation))
        {
            await members.Release(abandoned, cancellation);
            await users.Delete(abandoned, cancellation);
        }
    }

    private User Asked(string name, string email, string address, bool pending)
    {
        string trimmed = email.Trim();
        if (!EmailAddress.IsValid(trimmed))
        {
            throw new PortalException("That is not an email address.");
        }

        // Every attempt counts, so that the form cannot be used to flood someone with mail.
        string attempt = $"signup:{trimmed}";
        if (!throttle.IsAllowed(attempt, address))
        {
            throw new PortalException("Too many attempts. Wait 15 minutes and try again.");
        }

        throttle.Fail(attempt, address);
        return new User { Id = Guid.NewGuid().ToString("N"), Email = trimmed, Name = PersonName.Of(name), IsPending = pending, IsUnconfirmed = true };
    }

    private async Task ByMail(User asked, Invite? invite, CancellationToken cancellation)
    {
        await Cleanup(cancellation);
        User account;
        using (await gate.Enter(cancellation))
        {
            User? existing = await users.FindByEmail(asked.Email, cancellation);
            if (existing is null)
            {
                await Add(asked, invite, cancellation);
                account = asked;
            }
            else if (existing is { IsDisabled: false, PasswordHash: null })
            {
                account = existing.IsUnconfirmed ? existing with { Name = asked.Name, IsPending = asked.IsPending } : existing;
                if (invite is not null && !await members.Use(invite.Id, account.Id, cancellation))
                {
                    throw Gone();
                }

                await users.Save(account, cancellation);
            }
            else
            {
                account = existing;
            }
        }

        // The answer on the page is the same either way, so that it does not tell which addresses have accounts.
        if (account.PasswordHash is null)
        {
            if (!account.IsDisabled)
            {
                await accounts.SendLink(account.Id, cancellation);
            }
        }
        else if (!account.IsDisabled)
        {
            await mail.Queue(
                new OutgoingMail
                {
                    To = account.Email,
                    Subject = "You already have an account",
                    Text = $"Someone, perhaps you, asked for an account with this address, which has one. Sign in here:\n\n{(invite is null ? $"{config.PortalUrl}/login" : invites.Url(invite))}\n",
                },
                cancellation);
        }
    }

    private async Task Add(User user, Invite? invite, CancellationToken cancellation)
    {
        await users.Add(user, cancellation);
        if (invite is not null && !await members.Use(invite.Id, user.Id, cancellation))
        {
            await users.Delete(user.Id, cancellation);
            throw Gone();
        }
    }

    private PortalException Gone()
        => new("This invite link no longer works.");
}
