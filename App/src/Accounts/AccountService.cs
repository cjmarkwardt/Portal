namespace Markwardt.Portal;

/// <summary>
/// What can be done with accounts and roles, and the rules that hold while doing it.
/// </summary>
internal interface IAccountService
{
    /// <summary>Signs a user in and returns the cookie value of the new session.</summary>
    Task<string> SignIn(string email, string password, string address, CancellationToken cancellation = default);

    /// <summary>Adds a user without a password and returns the link that lets them choose one, which is also mailed to them.</summary>
    Task<string> Invite(string email, IReadOnlyCollection<long> roleIds, CancellationToken cancellation = default);

    /// <summary>Makes a new password link for a user, mails it and returns it.</summary>
    Task<string> SendLink(string userId, CancellationToken cancellation = default);

    /// <summary>Mails a reset link to a user who asked for one; administrators and unknown addresses get nothing.</summary>
    Task RequestReset(string email, CancellationToken cancellation = default);

    /// <summary>Tells whose password a link sets, or <see langword="null" /> when it no longer works.</summary>
    Task<User?> FindByLink(string token, CancellationToken cancellation = default);

    /// <summary>Sets the password of the user of a link and ends their sessions.</summary>
    Task UseLink(string token, string password, CancellationToken cancellation = default);

    /// <summary>Changes a user's own password and ends their other sessions.</summary>
    Task ChangePassword(string userId, string current, string password, string keepSession, CancellationToken cancellation = default);

    /// <summary>Ends one portal session with the app sessions under it.</summary>
    Task SignOut(Session session, CancellationToken cancellation = default);

    /// <summary>Ends every session of a user.</summary>
    Task SignOutEverywhere(string userId, CancellationToken cancellation = default);

    /// <summary>Changes the email a user signs in with.</summary>
    Task SetEmail(string userId, string email, CancellationToken cancellation = default);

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
    IPasswords passwords,
    ILoginThrottle throttle,
    IMailService mail,
    IConnectionRegistry connections,
    ISettingsStore settings,
    PortalConfig config) : IAccountService
{
    private readonly SemaphoreSlim changing = new(1, 1);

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
        if (!passwords.Verify(user?.PasswordHash, password) || user is null || user.IsDisabled)
        {
            throttle.Fail(email, address);
            throw new PortalException("The email or password is wrong.");
        }

        throttle.Succeed(email, address);
        return await sessions.Create(user.Id, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> Invite(string email, IReadOnlyCollection<long> roleIds, CancellationToken cancellation = default)
    {
        User user;
        await changing.WaitAsync(cancellation);
        try
        {
            string address = await Unused(email, null, cancellation);
            user = new User { Id = Guid.NewGuid().ToString("N"), Email = address };
            await users.Add(user, cancellation);
            await users.SetRoles(user.Id, roleIds, cancellation);
        }
        finally
        {
            changing.Release();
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
    public async Task UseLink(string token, string password, CancellationToken cancellation = default)
    {
        Check(password);
        User user;

        // Saving writes the whole account, so it must not cross a change an administrator makes meanwhile.
        await changing.WaitAsync(cancellation);
        try
        {
            user = await FindByLink(token, cancellation) ?? throw new PortalException("This link no longer works. Ask for a new one.");
            await users.Save(user with { PasswordHash = passwords.Hash(password) }, cancellation);
            await tokens.Delete(user.Id, cancellation);
        }
        finally
        {
            changing.Release();
        }

        await SignOutEverywhere(user.Id, cancellation);
    }

    /// <inheritdoc />
    public async Task ChangePassword(string userId, string current, string password, string keepSession, CancellationToken cancellation = default)
    {
        // A borrowed session must not be a way to guess the password.
        string attempt = $"change:{userId}";
        if (!throttle.IsAllowed(attempt, keepSession))
        {
            throw new PortalException("Too many failed attempts. Wait 15 minutes and try again.");
        }

        await changing.WaitAsync(cancellation);
        try
        {
            User user = await Require(userId, cancellation);
            if (user.IsDisabled || !passwords.Verify(user.PasswordHash, current))
            {
                throttle.Fail(attempt, keepSession);
                throw new PortalException("The current password is wrong.");
            }

            Check(password);
            await users.Save(user with { PasswordHash = passwords.Hash(password) }, cancellation);
            await tokens.Delete(userId, cancellation);
        }
        finally
        {
            changing.Release();
        }

        await sessions.DeleteAll(userId, keepSession, cancellation);
        connections.RevokeUser(userId, keepSession);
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
        await changing.WaitAsync(cancellation);
        try
        {
            User user = await Require(userId, cancellation);
            await users.Save(user with { Email = await Unused(email, userId, cancellation) }, cancellation);
            await tokens.Delete(userId, cancellation);
        }
        finally
        {
            changing.Release();
        }
    }

    /// <inheritdoc />
    public async Task SetRoles(string userId, IReadOnlyCollection<long> roleIds, CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        try
        {
            await Require(userId, cancellation);
            if (!roleIds.Contains(Role.AdminId))
            {
                await KeepAnAdmin(userId, cancellation);
            }

            await users.SetRoles(userId, roleIds, cancellation);
        }
        finally
        {
            changing.Release();
        }

        connections.RevokeUser(userId);
    }

    /// <inheritdoc />
    public async Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        try
        {
            User user = await Require(userId, cancellation);
            if (disabled)
            {
                await KeepAnAdmin(userId, cancellation);
            }

            await users.Save(user with { IsDisabled = disabled }, cancellation);
        }
        finally
        {
            changing.Release();
        }

        if (disabled)
        {
            await tokens.Delete(userId, cancellation);
            await SignOutEverywhere(userId, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Delete(string userId, CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        try
        {
            await KeepAnAdmin(userId, cancellation);
            await users.Delete(userId, cancellation);
        }
        finally
        {
            changing.Release();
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
            await users.Save(user with { PasswordHash = passwords.Hash(password), IsDisabled = false }, cancellation);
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
        await changing.WaitAsync(cancellation);
        try
        {
            if (!enabled && await users.CountOtherAdmins(string.Empty, cancellation) == 0)
            {
                throw new PortalException("First create an administrator account and choose its password.");
            }

            await settings.Set(localSetting, enabled ? null : "off", cancellation);
        }
        finally
        {
            changing.Release();
        }
    }

    private async Task<string> Link(User user, CancellationToken cancellation)
    {
        bool invite = user.PasswordHash is null;
        string token = await tokens.Create(user.Id, invite ? TimeSpan.FromDays(7) : TimeSpan.FromHours(1), cancellation);
        string link = $"{config.PortalUrl}/password?token={token}";
        await mail.Queue(
            new OutgoingMail
            {
                To = user.Email,
                Subject = invite ? "You are invited to the portal" : "Reset your portal password",
                Text = invite
                    ? $"An account was made for you. Choose your password here (the link works for 7 days):\n\n{link}\n"
                    : $"Choose a new password here (the link works for one hour):\n\n{link}\n\nIf you did not expect this, you can ignore it.\n",
            },
            cancellation);
        return link;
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
