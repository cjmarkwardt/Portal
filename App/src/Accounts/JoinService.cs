namespace Markwardt.Portal;

/// <summary>
/// How people make their own accounts: anyone signs up, choosing the password, also by way of a module's invite link.
/// </summary>
internal interface IJoinService
{
    /// <summary>
    /// Makes an account for a visitor. Where addresses are confirmed, the answer never tells whether the address has
    /// an account, and one that was not confirmed yet is replaced.
    /// </summary>
    /// <param name="name">The display name.</param>
    /// <param name="email">The address.</param>
    /// <param name="password">The password.</param>
    /// <param name="invite">The code of the invite link that led here.</param>
    /// <param name="address">Where it is asked from.</param>
    /// <param name="previous">The secret of an earlier code the browser had for this.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What came of it.</returns>
    Task<Joining> SignUp(string name, string email, string password, string? invite, string address, string? previous = null, CancellationToken cancellation = default);

    /// <summary>Deletes the accounts that were never confirmed, once their time is up.</summary>
    Task Cleanup(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class JoinService(
    IUserStore users,
    ICodes codes,
    IInviteService invites,
    IInviteStore members,
    INameRegistry names,
    ISignUpPolicy policy,
    IAccountGate gate,
    IPasswords passwords,
    ILoginThrottle throttle,
    IMailService mail,
    TimeProvider time) : IJoinService
{
    /// <inheritdoc />
    public async Task<Joining> SignUp(string name, string email, string password, string? invite, string address, string? previous = null, CancellationToken cancellation = default)
    {
        string to = email.Trim();
        if (!EmailAddress.IsValid(to))
        {
            throw new PortalException("That is not an email address.");
        }

        string given = PersonName.Required(name);
        if (passwords.Problem(password) is { } problem)
        {
            throw new PortalException(problem);
        }

        // Every attempt counts, so that the form cannot be used to flood someone with mail or to try out names.
        string attempt = $"signup:{to}";
        if (!throttle.IsAllowed(attempt, address))
        {
            throw new PortalException("Too many attempts. Wait 15 minutes and try again.");
        }

        throttle.Fail(attempt, address);
        Invite? joined = string.IsNullOrEmpty(invite) ? null : await invites.Find(invite, cancellation) ?? throw new PortalException("This invite link no longer works.");
        bool confirms = (await policy.Settings(cancellation)).ConfirmsEmail;
        bool mails = confirms && await mail.Settings(cancellation) is not null;
        await Cleanup(cancellation);

        // Hashed whether or not it is kept, so that how long this takes tells nothing about the address.
        string hash = passwords.Hash(password);
        User? account = null;
        IssuedCode? issued = null;
        using (await gate.Enter(cancellation))
        {
            User? existing = await users.FindByEmail(to, cancellation);
            bool replaced = existing is { IsUnconfirmed: true, IsDisabled: false };
            if (existing is not null && !replaced && !confirms)
            {
                throw new PortalException("There is already an account with this email. Log in instead.");
            }

            if (await names.IsTaken(given, email: to, cancellation: cancellation))
            {
                throw new PortalException("That name is taken.");
            }

            await policy.Count(address, mails, cancellation);
            if (existing is null || replaced)
            {
                account = new User { Id = Guid.NewGuid().ToString("N"), Email = to, Name = given, PasswordHash = hash, IsUnconfirmed = confirms, IsUnproven = !confirms };
            }

            // Before anything changes, so that a refusal leaves all as it was. An address that has an account is given a
            // code like any other, which nothing is mailed for.
            if (mails)
            {
                issued = await codes.Issue(CodePurpose.Register, to, address, previous, account is null ? null : new CodeSubject { UserId = account.Id }, cancellation);
            }

            if (account is not null)
            {
                // A new account in place of the unconfirmed one, so that nothing it was given, such as a role, passes to
                // whoever registers now.
                if (existing is not null)
                {
                    await members.Release(existing.Id, cancellation);
                    await users.Delete(existing.Id, cancellation);
                }

                await users.Add(account, cancellation);
                await members.Pend(account.Id, joined?.Id, cancellation);
                await names.Release(to, cancellation);
            }
            else
            {
                // Taken from others as long as a new account would take it.
                await names.Hold(to, given, cancellation);
            }
        }

        if (!confirms)
        {
            return new Joining { User = account, Invite = await invites.Confirmed(account!.Id, cancellation) };
        }

        if (account is not null && issued is not null)
        {
            await mail.Queue(
                new OutgoingMail
                {
                    UserId = account.Id,
                    To = account.Email,
                    Subject = "Your code to finish registering",
                    Text = $"Your code is {issued.Code}\n\nEnter it where you registered to finish making your account. It works for {codes.Lifetime.TotalMinutes:0} minutes, in that browser alone.\n\nIf you did not ask for an account, you can ignore this.\n",
                },
                cancellation);
        }

        return new Joining { IsMailed = mails, Secret = issued?.Secret, Waiting = mails ? null : account };
    }

    /// <inheritdoc />
    public async Task Cleanup(CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        foreach (string abandoned in await users.Abandoned(time.GetUtcNow() - AccountRules.UnconfirmedLifetime, cancellation))
        {
            await members.Release(abandoned, cancellation);
            await users.Delete(abandoned, cancellation);
        }
    }
}
