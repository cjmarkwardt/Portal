namespace Markwardt.Portal;

/// <summary>
/// What can be done with accounts and their roles, and the rules that hold while doing it.
/// </summary>
internal interface IAccountService
{
    /// <summary>Signs a user in and returns the cookie value of the new session.</summary>
    Task<string> SignIn(string email, string password, string address, CancellationToken cancellation = default);

    /// <summary>Signs in a user who showed who they are by a passkey, and returns the cookie value of the new session.</summary>
    Task<string> SignInAs(string userId, CancellationToken cancellation = default);

    /// <summary>Mails a reset link to a user who asked for one; administrators, disabled accounts and unknown addresses get nothing.</summary>
    Task RequestReset(string email, CancellationToken cancellation = default);

    /// <summary>Makes a password link for an administrator to pass on by hand.</summary>
    Task<string> MakeLink(string userId, CancellationToken cancellation = default);

    /// <summary>Tells whose password a link sets, or <see langword="null" /> when it no longer works.</summary>
    Task<User?> FindByLink(string token, CancellationToken cancellation = default);

    /// <summary>
    /// Sets the password of the user of a link, which also confirms the address and ends their sessions; where the
    /// address was not confirmed before, their passkeys go too. Returns the account as it was before.
    /// </summary>
    Task<User> UseLink(string token, string password, CancellationToken cancellation = default);

    /// <summary>Tells whose account a confirming link is for, or <see langword="null" /> when it no longer works.</summary>
    Task<User?> FindByConfirmation(string token, CancellationToken cancellation = default);

    /// <summary>Confirms the account of a mailed link, for whoever also knows the password chosen for it.</summary>
    Task<User> ConfirmByLink(string token, string password, string address, CancellationToken cancellation = default);

    /// <summary>Confirms an account's address by hand, as an administrator does.</summary>
    Task Confirm(string userId, CancellationToken cancellation = default);

    /// <summary>Changes a user's own password and ends their other sessions.</summary>
    Task ChangePassword(string userId, Proof proof, string password, string keepSession, CancellationToken cancellation = default);

    /// <summary>Checks that someone signed in is who the account is of.</summary>
    Task<User> Reauthenticate(string userId, Proof proof, string session, CancellationToken cancellation = default);

    /// <summary>Ends one portal session with the app sessions under it.</summary>
    Task SignOut(Session session, CancellationToken cancellation = default);

    /// <summary>Ends every session of a user.</summary>
    Task SignOutEverywhere(string userId, CancellationToken cancellation = default);

    /// <summary>Changes the email a user signs in with, as an administrator does.</summary>
    Task SetEmail(string userId, string email, CancellationToken cancellation = default);

    /// <summary>Changes a user's display name, which no other account may have. A new name is not verified.</summary>
    Task SetName(string userId, string name, CancellationToken cancellation = default);

    /// <summary>
    /// Moves a user's own account to another address: by a link mailed there where addresses are confirmed, and at once
    /// otherwise. Returns whether it has moved.
    /// </summary>
    Task<bool> RequestEmail(string userId, string email, Proof proof, string session, CancellationToken cancellation = default);

    /// <summary>Tells the address a link would move a user's account to, or <see langword="null" /> when it cannot.</summary>
    Task<string?> FindEmailChange(string userId, string token, CancellationToken cancellation = default);

    /// <summary>Moves a user's account to the address they confirmed.</summary>
    Task ConfirmEmail(string userId, string token, CancellationToken cancellation = default);

    /// <summary>Deletes the account of a user who asked for it and showed who they are, and what it wrote when asked.</summary>
    Task DeleteOwn(string userId, Proof proof, string session, bool withContent = false, CancellationToken cancellation = default);

    /// <summary>Gives or removes the checkmark of an account, when it still has the name that was looked at.</summary>
    Task SetVerified(string userId, bool verified, string name, CancellationToken cancellation = default);

    /// <summary>Replaces the roles of a user.</summary>
    Task SetRoles(string userId, IReadOnlyCollection<HeldRole> held, CancellationToken cancellation = default);

    /// <summary>Stops or lets a user sign in.</summary>
    Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default);

    /// <summary>Deletes a user, and what they wrote when asked.</summary>
    Task Delete(string userId, bool withContent = false, CancellationToken cancellation = default);

    /// <summary>Creates an administrator, or gives an existing account the role and a new password.</summary>
    Task MakeAdmin(string email, string password, CancellationToken cancellation = default);

    /// <summary>Tells whether this computer may administer the portal without signing in.</summary>
    Task<bool> IsLocalAdminEnabled(CancellationToken cancellation = default);

    /// <summary>Turns local administration on or off; off needs an administrator who can sign in.</summary>
    Task SetLocalAdmin(bool enabled, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AccountService(
    IUserStore users,
    IRoleStore roles,
    ISessionStore sessions,
    ITokenStore tokens,
    IEmailChangeStore emails,
    IInviteStore members,
    IInviteService invites,
    IPasskeyStore passkeys,
    INameRegistry names,
    ISignUpPolicy signUp,
    IAccountGate gate,
    IPasswords passwords,
    ILoginThrottle throttle,
    IMailService mail,
    IConnectionRegistry connections,
    IAccountHooks hooks,
    IAccountDeletion deletion,
    IModuleCatalog catalog,
    ISettingsStore settings,
    IMaintenance maintenance,
    PortalConfig config) : IAccountService
{
    private readonly string localSetting = "local_admin";

    // One answer for all, since an unconfirmed account is only there where nobody has the address: saying so would tell which addresses have accounts.
    private readonly string wrong = "The email or password is wrong, or the address is not confirmed yet.";

    /// <inheritdoc />
    public async Task<string> SignIn(string email, string password, string address, CancellationToken cancellation = default)
    {
        // No account or password is this long, and nothing of that size should be remembered or hashed.
        if (email.Length > 254 || password.Length > 200)
        {
            throw new PortalException(wrong);
        }

        using IDisposable taken = throttle.Begin(email, address) ?? throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
        User? user = await users.FindByEmail(email.Trim(), cancellation);
        bool right = passwords.Verify(user?.PasswordHash, password);
        if (!right || user is null || !user.IsActive)
        {
            throttle.Fail(email, address);
            throw new PortalException(wrong);
        }

        throttle.Succeed(email, address);
        await Admit(user, cancellation);
        return await sessions.Create(user.Id, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> SignInAs(string userId, CancellationToken cancellation = default)
    {
        User user = await users.Find(userId, cancellation) is { IsActive: true } found ? found : throw new PortalException("That account cannot sign in.");
        await Admit(user, cancellation);
        return await sessions.Create(user.Id, cancellation);
    }

    /// <inheritdoc />
    public async Task RequestReset(string email, CancellationToken cancellation = default)
    {
        User? user = await users.FindByEmail(email.Trim(), cancellation);
        if (user is null || user.IsDisabled || await IsAdmin(user.Id, cancellation) || await mail.Settings(cancellation) is null)
        {
            return;
        }

        string token = await tokens.Create(user.Id, TokenKind.Password, TimeSpan.FromHours(1), cancellation);
        await mail.Queue(
            new OutgoingMail
            {
                UserId = user.Id,
                To = user.Email,
                Subject = "Reset your portal password",
                Text = $"Choose a new password here (the link works for one hour):\n\n{config.PortalUrl}/password?token={token}\n\nIf you did not expect this, you can ignore it.\n",
            },
            cancellation);
    }

    /// <inheritdoc />
    public async Task<string> MakeLink(string userId, CancellationToken cancellation = default)
    {
        User user = await Require(userId, cancellation);
        if (user.IsDisabled)
        {
            throw new PortalException("Enable the account first.");
        }

        return $"{config.PortalUrl}/password?token={await tokens.Create(user.Id, TokenKind.Password, TimeSpan.FromDays(1), cancellation)}";
    }

    /// <inheritdoc />
    public async Task<User?> FindByLink(string token, CancellationToken cancellation = default)
    {
        string? userId = await tokens.Find(token, TokenKind.Password, cancellation);
        User? user = userId is null ? null : await users.Find(userId, cancellation);
        return user is { IsDisabled: false } ? user : null;
    }

    /// <inheritdoc />
    public async Task<User> UseLink(string token, string password, CancellationToken cancellation = default)
    {
        Check(password);
        User user;
        bool takenBack;

        // Saving writes the whole account, so it must not cross a change an administrator makes meanwhile.
        using (await gate.Enter(cancellation))
        {
            user = await FindByLink(token, cancellation) ?? throw new PortalException("This link no longer works. Ask for a new one.");

            // Whoever made an account with someone else's address keeps no way in.
            takenBack = !user.IsConfirmed;
            if (takenBack)
            {
                await passkeys.DeleteAll(user.Id, cancellation);
            }

            await users.Save(user with { PasswordHash = passwords.Hash(password), IsUnconfirmed = false, IsUnproven = false }, cancellation);
            await tokens.Delete(user.Id, cancellation: cancellation);
            await emails.Delete(user.Id, cancellation);
        }

        // A module is asked outside the gate: it may take as long as it likes without holding up other accounts.
        if (takenBack)
        {
            await hooks.ForgetDevices(user.Id, cancellation);
        }

        await SignOutEverywhere(user.Id, cancellation);
        await invites.Confirmed(user.Id, cancellation);
        return user;
    }

    /// <inheritdoc />
    public async Task<User?> FindByConfirmation(string token, CancellationToken cancellation = default)
    {
        string? userId = await tokens.Find(token, TokenKind.Confirm, cancellation);
        User? user = userId is null ? null : await users.Find(userId, cancellation);
        return user is { IsDisabled: false, IsUnconfirmed: true } ? user : null;
    }

    /// <inheritdoc />
    public async Task<User> ConfirmByLink(string token, string password, string address, CancellationToken cancellation = default)
    {
        User user;
        using (await gate.Enter(cancellation))
        {
            user = await FindByConfirmation(token, cancellation) ?? throw new PortalException("This link no longer works. Sign up again.");
            string attempt = $"confirm:{user.Id}";
            if (!throttle.IsAllowed(attempt, address))
            {
                throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
            }

            if (!passwords.Verify(user.PasswordHash, password))
            {
                throttle.Fail(attempt, address);
                throw new PortalException("That is not the password this account was made with.");
            }

            await users.Save(user with { IsUnconfirmed = false, IsUnproven = false }, cancellation);
            await tokens.Delete(user.Id, cancellation: cancellation);
        }

        await invites.Confirmed(user.Id, cancellation);
        return user;
    }

    /// <inheritdoc />
    public async Task Confirm(string userId, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            User user = await Require(userId, cancellation);
            if (user.IsConfirmed)
            {
                throw new PortalException("That account is already confirmed.");
            }

            await users.Save(user with { IsUnconfirmed = false, IsUnproven = false }, cancellation);
            await tokens.Delete(userId, TokenKind.Confirm, cancellation);
        }

        await invites.Confirmed(userId, cancellation);
    }

    /// <inheritdoc />
    public async Task ChangePassword(string userId, Proof proof, string password, string keepSession, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            User user = await Reauthenticate(userId, proof, keepSession, cancellation);
            Check(password);
            await users.Save(user with { PasswordHash = passwords.Hash(password) }, cancellation);
            await tokens.Delete(userId, cancellation: cancellation);
            await emails.Delete(userId, cancellation);
        }

        await sessions.DeleteAll(userId, keepSession, cancellation);
        connections.RevokeUser(userId, keepSession);
    }

    /// <inheritdoc />
    public async Task<User> Reauthenticate(string userId, Proof proof, string session, CancellationToken cancellation = default)
    {
        // A borrowed session must not be a way to guess the password.
        string attempt = $"change:{userId}";
        using IDisposable taken = throttle.Begin(attempt, session) ?? throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
        User user = await Require(userId, cancellation);
        bool right = proof.PasskeyOwner is { } owner ? owner == userId : passwords.Verify(user.PasswordHash, proof.Password);
        if (user.IsDisabled || !right)
        {
            throttle.Fail(attempt, session);
            throw new PortalException("The password is wrong.");
        }

        return user;
    }

    /// <inheritdoc />
    public async Task<bool> RequestEmail(string userId, string email, Proof proof, string session, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        User user = await Reauthenticate(userId, proof, session, cancellation);
        string address = Address(email);
        if (address == user.Email)
        {
            throw new PortalException("That is already your address.");
        }

        bool mails = await mail.Settings(cancellation) is not null;
        bool confirms = (await signUp.Settings(cancellation)).ConfirmsEmail;
        if (confirms && !mails)
        {
            throw new PortalException("Mail is not set up, so ask an administrator to change it.");
        }

        if (!signUp.AllowsAddressChange(userId))
        {
            throw new PortalException("Too many address changes today. Try again tomorrow.");
        }

        if (!confirms)
        {
            string free = await Unused(address, userId, cancellation);
            await users.Save(user with { Email = free, IsUnproven = true, IsVerified = false }, cancellation);
            await tokens.Delete(userId, cancellation: cancellation);
            await emails.Delete(userId, cancellation);
            if (mails)
            {
                await Warn(user, $"Your account was moved to {free}.", cancellation);
            }

            return true;
        }

        // Another account's address gets nothing, and all else is the same, so that it does not tell which addresses have accounts.
        User? existing = await users.FindByEmail(address, cancellation);
        if (existing is null || existing.Id == userId || existing.IsUnconfirmed)
        {
            string token = await emails.Create(userId, address, cancellation);
            await mail.Queue(
                new OutgoingMail
                {
                    UserId = userId,
                    To = address,
                    Subject = "Confirm your new address",
                    Text = $"Open this link, signed in to your account, to use this address (it works for one day):\n\n{config.PortalUrl}/email?token={token}\n\nIf you did not ask for this, you can ignore it.\n",
                },
                cancellation);
        }

        await Warn(user, $"Someone signed in to your account asked to move it to {address}.", cancellation);
        return false;
    }

    /// <inheritdoc />
    public async Task<string?> FindEmailChange(string userId, string token, CancellationToken cancellation = default)
        => await emails.Find(token, cancellation) is { } change && change.UserId == userId ? change.Email : null;

    /// <inheritdoc />
    public async Task ConfirmEmail(string userId, string token, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        string address = await FindEmailChange(userId, token, cancellation) ?? throw new PortalException("This link no longer works for this account.");
        User user = await Require(userId, cancellation);

        // Whoever confirms the address takes it from an account that never showed it was theirs to sign up with.
        if (await users.FindByEmail(address, cancellation) is { IsUnconfirmed: true, IsDisabled: false } unconfirmed)
        {
            await users.Delete(unconfirmed.Id, cancellation);
        }

        await users.Save(user with { Email = await Unused(address, userId, cancellation), IsVerified = false, IsUnproven = false }, cancellation);
        await tokens.Delete(userId, cancellation: cancellation);
        await emails.Delete(userId, cancellation);
    }

    /// <inheritdoc />
    public async Task SetEmail(string userId, string email, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        User user = await Require(userId, cancellation);
        string address = await Unused(email, userId, cancellation);
        if (address == user.Email)
        {
            return;
        }

        await users.Save(user with { Email = address, IsVerified = false }, cancellation);
        await tokens.Delete(userId, cancellation: cancellation);
        await emails.Delete(userId, cancellation);
    }

    /// <inheritdoc />
    public async Task SetName(string userId, string name, CancellationToken cancellation = default)
    {
        string given = PersonName.Required(name);
        using IDisposable pass = await gate.Enter(cancellation);
        User user = await Require(userId, cancellation);
        // Of two who share a name from before names were unique, the older one keeps it.
        bool keeps = PersonName.Key(given) == PersonName.Key(user.Name) && !await users.IsNameShared(userId, cancellation);
        if (!keeps && await names.IsTaken(given, userId, user.Email, cancellation))
        {
            throw new PortalException("That name is taken.");
        }

        await users.Save(user with { Name = given, IsVerified = user.IsVerified && given == user.Name }, cancellation);
    }

    /// <inheritdoc />
    public async Task SetVerified(string userId, bool verified, string name, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        User user = await Require(userId, cancellation);
        if (verified && (user.Name.Length == 0 || user.IsUnconfirmed))
        {
            throw new PortalException("Only a confirmed account with a name can be verified.");
        }

        // A checkmark is of the name that was looked at.
        if (verified && user.Name != name)
        {
            throw new PortalException("The name changed meanwhile. Look again.");
        }

        await users.Save(user with { IsVerified = verified }, cancellation);
    }

    /// <inheritdoc />
    public async Task SetRoles(string userId, IReadOnlyCollection<HeldRole> held, CancellationToken cancellation = default)
    {
        HashSet<HeldRole> offered =
        [
            HeldRole.Admin,
            HeldRole.Verifier,
            .. catalog.Modules.SelectMany(module => module.Manifest.OfferedRoles.Select(role => new HeldRole(module.Id, role.Id))),
        ];
        if (!held.All(offered.Contains))
        {
            throw new PortalException("There is no such role.");
        }

        using (await gate.Enter(cancellation))
        {
            await Require(userId, cancellation);
            if (!held.Contains(HeldRole.Admin))
            {
                await KeepAnAdmin(userId, cancellation);
            }

            await roles.Set(userId, held, [.. catalog.Modules.Select(module => module.Id)], cancellation);
        }

        connections.RevokeUser(userId);
    }

    /// <inheritdoc />
    public async Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            User user = await Require(userId, cancellation);
            if (disabled)
            {
                await KeepAnAdmin(userId, cancellation);
            }

            await users.Save(user with { IsDisabled = disabled }, cancellation);
            if (disabled)
            {
                await tokens.Delete(userId, cancellation: cancellation);
                await emails.Delete(userId, cancellation);
            }
        }

        if (disabled)
        {
            await SignOutEverywhere(userId, cancellation);
        }

        await hooks.SetDisabled(userId, disabled, cancellation);
    }

    /// <inheritdoc />
    public async Task Delete(string userId, bool withContent = false, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            await Require(userId, cancellation);
            await KeepAnAdmin(userId, cancellation);
            await members.Release(userId, cancellation);
            await deletion.Erase(userId, withContent, cancellation);
        }

        await Deleted(userId);
    }

    /// <inheritdoc />
    public async Task DeleteOwn(string userId, Proof proof, string session, bool withContent = false, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            await Reauthenticate(userId, proof, session, cancellation);
            await KeepAnAdmin(userId, cancellation);
            await members.Release(userId, cancellation);
            await deletion.Erase(userId, withContent, cancellation);
        }

        await Deleted(userId);
    }

    /// <inheritdoc />
    public async Task SignOut(Session session, CancellationToken cancellation = default)
    {
        await sessions.Delete(session.RootId, cancellation);
        connections.RevokeSession(session.RootId);
    }

    /// <inheritdoc />
    public async Task SignOutEverywhere(string userId, CancellationToken cancellation = default)
    {
        await sessions.DeleteAll(userId, cancellation: cancellation);
        connections.RevokeUser(userId);
    }

    /// <inheritdoc />
    public async Task MakeAdmin(string email, string password, CancellationToken cancellation = default)
    {
        Check(password);
        User? user = await users.FindByEmail(email.Trim(), cancellation);
        if (user is null)
        {
            user = new User { Id = Guid.NewGuid().ToString("N"), Email = Address(email), PasswordHash = passwords.Hash(password) };
            await users.Add(user, cancellation);
        }
        else
        {
            if (!user.IsConfirmed)
            {
                await passkeys.DeleteAll(user.Id, cancellation);
                await hooks.ForgetDevices(user.Id, cancellation);
            }

            await users.Save(user with { PasswordHash = passwords.Hash(password), IsDisabled = false, IsUnconfirmed = false, IsUnproven = false }, cancellation);
        }

        IReadOnlyList<HeldRole> current = await roles.Held(user.Id, cancellation);
        await roles.Set(user.Id, [HeldRole.Admin, .. current.Where(role => role.Module.Length == 0)], [], cancellation);
        await tokens.Delete(user.Id, cancellation: cancellation);
        await SignOutEverywhere(user.Id, cancellation);
        await invites.Confirmed(user.Id, cancellation);
    }

    /// <inheritdoc />
    public async Task<bool> IsLocalAdminEnabled(CancellationToken cancellation = default)
        => await settings.Get(localSetting, cancellation) != "off";

    /// <inheritdoc />
    public async Task SetLocalAdmin(bool enabled, CancellationToken cancellation = default)
    {
        // Under the same lock as the changes that remove administrators, so that the last way in cannot go from both sides at once.
        using IDisposable pass = await gate.Enter(cancellation);
        if (!enabled && await users.CountOtherAdmins(string.Empty, cancellation) == 0)
        {
            throw new PortalException("First make an administrator of an account that can sign in.");
        }

        await settings.Set(localSetting, enabled ? null : "off", cancellation);
    }

    // The account is gone whether or not whoever asked waits for the rest.
    private async Task Deleted(string userId)
    {
        connections.RevokeUser(userId);
        await deletion.Tell(CancellationToken.None);
    }

    private Task Warn(User user, string what, CancellationToken cancellation)
        => mail.Queue(
            new OutgoingMail { UserId = user.Id, To = user.Email, Subject = "Your address is being changed", Text = $"{what} If that was not you, change your password at {config.PortalUrl}/account.\n" },
            cancellation);

    private async Task<User> Require(string userId, CancellationToken cancellation)
        => await users.Find(userId, cancellation) ?? throw new PortalException("That user no longer exists.");

    private void Check(string password)
    {
        if (passwords.Problem(password) is { } problem)
        {
            throw new PortalException(problem);
        }
    }

    private string Address(string email)
    {
        string trimmed = email.Trim();
        return EmailAddress.IsValid(trimmed) ? trimmed : throw new PortalException("That is not an email address.");
    }

    private async Task<string> Unused(string email, string? owner, CancellationToken cancellation)
    {
        string address = Address(email);
        User? existing = await users.FindByEmail(address, cancellation);
        return existing is null || existing.Id == owner ? address : throw new PortalException("An account with that email already exists.");
    }

    // In maintenance only admins sign in.
    private async Task Admit(User user, CancellationToken cancellation = default)
    {
        if (maintenance.IsClosed && !await IsAdmin(user.Id, cancellation))
        {
            throw new PortalException(maintenance.Notice);
        }
    }

    private async Task<bool> IsAdmin(string userId, CancellationToken cancellation)
        => (await roles.Held(userId, cancellation)).Contains(HeldRole.Admin);

    private async Task KeepAnAdmin(string userId, CancellationToken cancellation)
    {
        // While local administration is on, there is always a way in.
        if (!await IsLocalAdminEnabled(cancellation) && await IsAdmin(userId, cancellation) && await users.CountOtherAdmins(userId, cancellation) == 0)
        {
            throw new PortalException("This is the last administrator who can sign in.");
        }
    }
}
