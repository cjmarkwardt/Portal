namespace Markwardt.Portal;

/// <summary>
/// What can be done with accounts and roles, and the rules that hold while doing it.
/// </summary>
internal interface IAccountService
{
    /// <summary>Signs a user in and returns the cookie value of the new session.</summary>
    Task<string> SignIn(string email, string password, string address, CancellationToken cancellation = default);

    /// <summary>Adds a user without a password and returns the link that lets them choose one, which is also mailed to them.</summary>
    Task<string> Invite(string email, IReadOnlyCollection<long> roleIds, string name = "", CancellationToken cancellation = default);

    /// <summary>Makes a new password link for a user, mails it and returns it.</summary>
    Task<string> SendLink(string userId, CancellationToken cancellation = default);

    /// <summary>Mails a reset link to a user who asked for one; administrators and unknown addresses get nothing.</summary>
    Task RequestReset(string email, CancellationToken cancellation = default);

    /// <summary>Tells whose password a link sets, or <see langword="null" /> when it no longer works.</summary>
    Task<User?> FindByLink(string token, CancellationToken cancellation = default);

    /// <summary>Sets the password of the user of a link, which also confirms the address, ends their sessions and returns the account as it then is.</summary>
    Task<User> UseLink(string token, string password, CancellationToken cancellation = default);

    /// <summary>Changes a user's own password and ends their other sessions.</summary>
    Task ChangePassword(string userId, string current, string password, string keepSession, CancellationToken cancellation = default);

    /// <summary>Ends one portal session with the app sessions under it.</summary>
    Task SignOut(Session session, CancellationToken cancellation = default);

    /// <summary>Ends every session of a user.</summary>
    Task SignOutEverywhere(string userId, CancellationToken cancellation = default);

    /// <summary>Changes the email a user signs in with, as an administrator does.</summary>
    Task SetEmail(string userId, string email, CancellationToken cancellation = default);

    /// <summary>Changes a user's name; one who changes their own is no longer verified.</summary>
    Task SetName(string userId, string name, bool own, CancellationToken cancellation = default);

    /// <summary>Mails a link to a new address that moves the account there once confirmed.</summary>
    Task RequestEmail(string userId, string email, string password, string session, CancellationToken cancellation = default);

    /// <summary>Tells the address a link would move a user's account to, or <see langword="null" /> when it cannot.</summary>
    Task<string?> FindEmailChange(string userId, string token, CancellationToken cancellation = default);

    /// <summary>Moves a user's account to the address they confirmed.</summary>
    Task ConfirmEmail(string userId, string token, CancellationToken cancellation = default);

    /// <summary>Deletes the account of a user who asked for it with their password.</summary>
    Task DeleteOwn(string userId, string password, string session, CancellationToken cancellation = default);

    /// <summary>Lets an account that waits for approval sign in, and tells its owner.</summary>
    Task Approve(string userId, CancellationToken cancellation = default);

    /// <summary>Marks an account as being who it says, or takes the mark away.</summary>
    Task SetVerified(string userId, bool verified, CancellationToken cancellation = default);

    /// <summary>Replaces the roles of a user.</summary>
    Task SetRoles(string userId, IReadOnlyCollection<long> roleIds, CancellationToken cancellation = default);

    /// <summary>Stops or lets a user sign in.</summary>
    Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default);

    /// <summary>Deletes a user.</summary>
    Task Delete(string userId, CancellationToken cancellation = default);

    /// <summary>Adds a role.</summary>
    Task AddRole(string name, CancellationToken cancellation = default);

    /// <summary>Renames a role.</summary>
    Task RenameRole(long roleId, string name, CancellationToken cancellation = default);

    /// <summary>Deletes a role.</summary>
    Task DeleteRole(long roleId, CancellationToken cancellation = default);

    /// <summary>Replaces what a role grants.</summary>
    Task SetGrants(long roleId, IReadOnlyCollection<Grant> grants, CancellationToken cancellation = default);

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
    IInviteStore invites,
    IAccountGate gate,
    IPasswords passwords,
    ILoginThrottle throttle,
    IMailService mail,
    IConnectionRegistry connections,
    ISettingsStore settings,
    PortalConfig config) : IAccountService
{
    private readonly string localSetting = "local_admin";

    /// <inheritdoc />
    public async Task<string> SignIn(string email, string password, string address, CancellationToken cancellation = default)
    {
        // No account or password is this long, and nothing of that size should be remembered or hashed.
        if (email.Length > 254 || password.Length > 200)
        {
            throw new PortalException("The email or password is wrong.");
        }

        if (!throttle.IsAllowed(email, address))
        {
            throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
        }

        User? user = await users.FindByEmail(email.Trim(), cancellation);
        bool right = passwords.Verify(user?.PasswordHash, password);

        // Only whoever knows the password learns that the account is there and waits.
        if (right && user is { IsPending: true })
        {
            throw new PortalException("Your account is waiting for approval.");
        }

        if (!right || user is null || user.IsDisabled)
        {
            throttle.Fail(email, address);
            throw new PortalException("The email or password is wrong.");
        }

        throttle.Succeed(email, address);
        return await sessions.Create(user.Id, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> Invite(string email, IReadOnlyCollection<long> roleIds, string name = "", CancellationToken cancellation = default)
    {
        User user;
        using (await gate.Enter(cancellation))
        {
            string address = await Unused(email, null, cancellation);
            user = new User { Id = Guid.NewGuid().ToString("N"), Email = address, Name = PersonName.Of(name) };
            await users.Add(user, cancellation);
            await users.SetRoles(user.Id, roleIds, cancellation);
        }

        return await Link(user, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> SendLink(string userId, CancellationToken cancellation = default)
        => await Link(await Require(userId, cancellation), cancellation);

    /// <inheritdoc />
    public async Task RequestReset(string email, CancellationToken cancellation = default)
    {
        User? user = await users.FindByEmail(email.Trim(), cancellation);
        if (user is null || user.IsDisabled || await IsAdmin(user.Id, cancellation))
        {
            return;
        }

        await Link(user, cancellation);
    }

    /// <inheritdoc />
    public async Task<User?> FindByLink(string token, CancellationToken cancellation = default)
    {
        string? userId = await tokens.Find(token, cancellation);
        User? user = userId is null ? null : await users.Find(userId, cancellation);
        return user is { IsDisabled: false } ? user : null;
    }

    /// <inheritdoc />
    public async Task<User> UseLink(string token, string password, CancellationToken cancellation = default)
    {
        Check(password);
        User user;

        // Saving writes the whole account, so it must not cross a change an administrator makes meanwhile.
        using (await gate.Enter(cancellation))
        {
            user = await FindByLink(token, cancellation) ?? throw new PortalException("This link no longer works. Ask for a new one.");

            // The address is confirmed now; what still needs approval cannot sign in until it has it.
            user = user with { PasswordHash = passwords.Hash(password), IsUnconfirmed = false, IsDisabled = user.IsPending };
            await users.Save(user, cancellation);
            await tokens.Delete(user.Id, cancellation);
        }

        await SignOutEverywhere(user.Id, cancellation);
        return user;
    }

    /// <inheritdoc />
    public async Task ChangePassword(string userId, string current, string password, string keepSession, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            User user = await Reauthenticate(userId, current, keepSession, cancellation);
            Check(password);
            await users.Save(user with { PasswordHash = passwords.Hash(password) }, cancellation);
            await tokens.Delete(userId, cancellation);
            await emails.Delete(userId, cancellation);
        }

        await sessions.DeleteAll(userId, keepSession, cancellation);
        connections.RevokeUser(userId, keepSession);
    }

    /// <inheritdoc />
    public async Task RequestEmail(string userId, string email, string password, string session, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        User user = await Reauthenticate(userId, password, session, cancellation);
        string address = Address(email);
        if (address == user.Email)
        {
            throw new PortalException("That is already your address.");
        }

        if (await mail.Settings(cancellation) is null)
        {
            throw new PortalException("Mail is not set up, so ask an administrator to change it.");
        }

        // Another account's address gets nothing, and the answer is the same, so that it does not tell which exist.
        User? existing = await users.FindByEmail(address, cancellation);
        if (existing is not null && existing.Id != userId)
        {
            return;
        }

        string token = await emails.Create(userId, address, cancellation);
        await mail.Queue(
            new OutgoingMail
            {
                To = address,
                Subject = "Confirm your new address",
                Text = $"Open this link, signed in to your account, to use this address (it works for one day):\n\n{config.PortalUrl}/email?token={token}\n\nIf you did not ask for this, you can ignore it.\n",
            },
            cancellation);
        await mail.Queue(
            new OutgoingMail
            {
                To = user.Email,
                Subject = "Your address is being changed",
                Text = $"Someone signed in to your account asked to move it to {address}. If that was not you, change your password at {config.PortalUrl}/account.\n",
            },
            cancellation);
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
        await users.Save(user with { Email = await Unused(address, userId, cancellation), IsVerified = false }, cancellation);
        await tokens.Delete(userId, cancellation);
        await emails.Delete(userId, cancellation);
    }

    /// <inheritdoc />
    public async Task SetName(string userId, string name, bool own, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        User user = await Require(userId, cancellation);
        string given = PersonName.Of(name);
        await users.Save(user with { Name = given, IsVerified = user.IsVerified && (!own || given == user.Name) }, cancellation);
    }

    /// <inheritdoc />
    public async Task SetVerified(string userId, bool verified, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        await users.Save(await Require(userId, cancellation) with { IsVerified = verified }, cancellation);
    }

    /// <inheritdoc />
    public async Task Approve(string userId, CancellationToken cancellation = default)
    {
        User user;
        using (await gate.Enter(cancellation))
        {
            user = await Require(userId, cancellation);
            if (!user.IsPending || user.PasswordHash is null)
            {
                throw new PortalException("That account is not waiting for approval.");
            }

            await users.Save(user with { IsPending = false, IsDisabled = false }, cancellation);
        }

        await mail.Queue(new OutgoingMail { To = user.Email, Subject = "Your account was approved", Text = $"You can sign in now:\n\n{config.PortalUrl}/login\n" }, cancellation);
    }

    /// <inheritdoc />
    public async Task DeleteOwn(string userId, string password, string session, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            await Reauthenticate(userId, password, session, cancellation);
            await KeepAnAdmin(userId, cancellation);
            await invites.Release(userId, cancellation);
            await users.Delete(userId, cancellation);
        }

        connections.RevokeUser(userId);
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
    public async Task SetEmail(string userId, string email, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        User user = await Require(userId, cancellation);
        await users.Save(user with { Email = await Unused(email, userId, cancellation) }, cancellation);
        await tokens.Delete(userId, cancellation);
        await emails.Delete(userId, cancellation);
    }

    /// <inheritdoc />
    public async Task SetRoles(string userId, IReadOnlyCollection<long> roleIds, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            await Require(userId, cancellation);
            if (!roleIds.Contains(Role.AdminId))
            {
                await KeepAnAdmin(userId, cancellation);
            }

            await users.SetRoles(userId, roleIds, cancellation);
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

            await users.Save(user with { IsDisabled = disabled, IsPending = disabled && user.IsPending }, cancellation);
        }

        if (disabled)
        {
            await tokens.Delete(userId, cancellation);
            await emails.Delete(userId, cancellation);
            await SignOutEverywhere(userId, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Delete(string userId, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            await KeepAnAdmin(userId, cancellation);
            await users.Delete(userId, cancellation);
        }

        connections.RevokeUser(userId);
    }

    /// <inheritdoc />
    public async Task AddRole(string name, CancellationToken cancellation = default)
        => await roles.Add(await UnusedRole(name, null, cancellation), cancellation);

    /// <inheritdoc />
    public async Task RenameRole(long roleId, string name, CancellationToken cancellation = default)
    {
        NotAdminRole(roleId);
        await roles.Rename(roleId, await UnusedRole(name, roleId, cancellation), cancellation);
    }

    /// <inheritdoc />
    public async Task DeleteRole(long roleId, CancellationToken cancellation = default)
    {
        NotAdminRole(roleId);
        IReadOnlyList<string> members = await roles.Members(roleId, cancellation);
        await roles.Delete(roleId, cancellation);
        Revoke(members);
    }

    /// <inheritdoc />
    public async Task SetGrants(long roleId, IReadOnlyCollection<Grant> grants, CancellationToken cancellation = default)
    {
        NotAdminRole(roleId);
        await roles.SetGrants(roleId, grants, cancellation);
        Revoke(await roles.Members(roleId, cancellation));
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
            await users.Save(user with { PasswordHash = passwords.Hash(password), IsDisabled = false, IsPending = false, IsUnconfirmed = false }, cancellation);
        }

        IReadOnlyList<Role> current = await users.Roles(user.Id, cancellation);
        await users.SetRoles(user.Id, [Role.AdminId, .. current.Select(role => role.Id)], cancellation);
        await tokens.Delete(user.Id, cancellation);
        await SignOutEverywhere(user.Id, cancellation);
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
            throw new PortalException("First create an administrator account and choose its password.");
        }

        await settings.Set(localSetting, enabled ? null : "off", cancellation);
    }

    private async Task<string> Link(User user, CancellationToken cancellation)
    {
        bool invite = user.PasswordHash is null;
        string token = await tokens.Create(user.Id, user.IsUnconfirmed ? TimeSpan.FromDays(1) : invite ? TimeSpan.FromDays(7) : TimeSpan.FromHours(1), cancellation);
        string link = $"{config.PortalUrl}/password?token={token}";
        await mail.Queue(
            new OutgoingMail
            {
                To = user.Email,
                Subject = user.IsUnconfirmed ? "Confirm your account" : invite ? "You are invited to the portal" : "Reset your portal password",
                Text = user.IsUnconfirmed
                    ? $"Choose your password here to finish making your account (the link works for one day):\n\n{link}\n\nIf you did not ask for an account, you can ignore it.\n"
                    : invite
                        ? $"An account was made for you. Choose your password here (the link works for 7 days):\n\n{link}\n"
                        : $"Choose a new password here (the link works for one hour):\n\n{link}\n\nIf you did not expect this, you can ignore it.\n",
            },
            cancellation);
        return link;
    }

    private async Task<User> Reauthenticate(string userId, string password, string session, CancellationToken cancellation)
    {
        // A borrowed session must not be a way to guess the password.
        string attempt = $"change:{userId}";
        if (!throttle.IsAllowed(attempt, session))
        {
            throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
        }

        User user = await Require(userId, cancellation);
        if (user.IsDisabled || !passwords.Verify(user.PasswordHash, password))
        {
            throttle.Fail(attempt, session);
            throw new PortalException("The current password is wrong.");
        }

        return user;
    }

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

    private async Task<string> UnusedRole(string name, long? owner, CancellationToken cancellation)
    {
        string trimmed = name.Trim();
        if (trimmed.Length is 0 or > 40 || trimmed.Contains(','))
        {
            throw new PortalException("A role name has 1 to 40 characters and no commas.");
        }

        return (await roles.List(cancellation)).Any(role => role.Id != owner && string.Equals(role.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            ? throw new PortalException("A role with that name already exists.")
            : trimmed;
    }

    private async Task<bool> IsAdmin(string userId, CancellationToken cancellation)
        => (await users.Roles(userId, cancellation)).Any(role => role.IsAdmin);

    private async Task KeepAnAdmin(string userId, CancellationToken cancellation)
    {
        // While local administration is on, there is always a way in.
        if (!await IsLocalAdminEnabled(cancellation) && await IsAdmin(userId, cancellation) && await users.CountOtherAdmins(userId, cancellation) == 0)
        {
            throw new PortalException("This is the last administrator who can sign in.");
        }
    }

    private void NotAdminRole(long roleId)
    {
        if (roleId == Role.AdminId)
        {
            throw new PortalException("The Admin role cannot be changed.");
        }
    }

    private void Revoke(IReadOnlyList<string> userIds)
    {
        foreach (string userId in userIds)
        {
            connections.RevokeUser(userId);
        }
    }
}
