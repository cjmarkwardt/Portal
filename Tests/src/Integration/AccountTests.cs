namespace Markwardt.Portal.Tests.Integration;

public sealed class AccountTests
{
    [Fact]
    public async Task InvitedUsersChooseAPasswordAndRolesControlThem()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();

        Reply invited = await admin.Do($"{portal.Url}/api/admin/users", new UserInviteRequest { Email = "sam@example.test" });
        string token = Token(invited.Link!);

        using Browser sam = portal.Browser();
        Assert.Equal("sam@example.test", (await sam.Read<LinkView>($"{portal.Url}/api/password?token={token}")).Email);
        Assert.Contains("differ", (await sam.Post($"{portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = portal.Password, Again = "something else 123" })).Message);
        Assert.Contains("at least 12", (await sam.Post($"{portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = "short", Again = "short" })).Message);
        Assert.Contains("Password saved", (await sam.Do($"{portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = portal.Password, Again = portal.Password })).Message);
        Assert.Equal(HttpStatusCode.BadRequest, (await sam.Call($"{portal.Url}/api/password?token={token}")).Status);

        using Browser signedIn = await portal.SignedIn("sam@example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.Call($"{portal.Url}/api/admin/users")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await signedIn.Get($"{portal.Url}/admin/users")).Status);
        using Browser again = await portal.SignedIn("sam@example.test");

        string next = "a brand new password";
        Reply changed = await signedIn.Do($"{portal.Url}/api/account/password", new NewPasswordRequest { Current = portal.Password, Password = next, Again = next });
        Assert.Contains("Password changed", changed.Message);
        Assert.Equal("sam@example.test", (await signedIn.Read<MeView>($"{portal.Url}/api/me")).Email);
        Assert.False((await again.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.Equal("/login", (await again.Get($"{portal.Url}/account")).Address.AbsolutePath);

        using Browser elsewhere = await portal.SignedIn("sam@example.test", next);
        Assert.Equal("/login", (await signedIn.Do($"{portal.Url}/api/session/everywhere")).Url);
        Assert.False((await elsewhere.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
    }

    [Fact]
    public async Task AdministratorsManageRolesAndAccounts()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        string roles = $"{portal.Url}/api/admin/roles";
        string users = $"{portal.Url}/api/admin/users";

        Assert.Contains("Role added", (await admin.Do(roles, new NameRequest { Name = "Editors" })).Message);
        long role = (await admin.Read<List<RoleView>>(roles)).Single(found => found.Name == "Editors").Id;
        await admin.Do($"{roles}/{role}/name", new NameRequest { Name = "Writers" });
        Assert.Equal("Writers", (await admin.Read<RoleDetail>($"{roles}/{role}")).Name);
        Assert.Contains("already exists", (await admin.Post(roles, new NameRequest { Name = "writers" })).Message);

        await admin.Do(users, new UserInviteRequest { Email = "sam@example.test", Name = "Sam", Roles = [role] });
        UserRow row = (await admin.Read<UsersView>(users)).Users.Single(user => user.Email == "sam@example.test");
        Assert.Equal(("Sam", "Writers", "Invited", false), (row.Name, row.Roles, row.State, row.IsVerified));
        string page = $"{users}/{row.Id}";

        await admin.Do($"{page}/email", new EmailRequest { Email = "samuel@example.test" });
        await admin.Do($"{page}/name", new NameRequest { Name = "Samuel" });
        await admin.Do($"{page}/verify");
        UserView shown = await admin.Read<UserView>(page);
        Assert.Equal(("samuel@example.test", "Samuel", true), (shown.Email, shown.Name, shown.IsVerified));
        await admin.Do($"{page}/unverify");
        Assert.False((await admin.Read<UserView>(page)).IsVerified);
        Assert.Contains("/password?token=", (await admin.Do($"{page}/link")).Link);
        await admin.Do($"{page}/disable");
        Assert.Equal("Disabled", (await admin.Read<UserView>(page)).State);
        await admin.Do($"{page}/enable");
        await admin.Do($"{page}/roles", new RolesRequest());
        Assert.Empty((await admin.Read<UserView>(page)).Roles);
        Assert.Contains("not waiting", (await admin.Post($"{page}/approve")).Message);
        Assert.Equal("/admin/users", (await admin.Do($"{page}/delete")).Url);
        Assert.DoesNotContain((await admin.Read<UsersView>(users)).Users, user => user.Id == row.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call(page)).Status);

        await admin.Do($"{portal.Url}/api/admin/system/local/off");
        string own = (await admin.Read<UsersView>(users)).Users.Single(user => user.Email == "admin@example.test").Id;
        Assert.Contains("last administrator", (await admin.Post($"{users}/{own}/delete")).Message);
        Assert.Contains("last administrator", (await admin.Post($"{portal.Url}/api/account/delete", new PasswordRequest { Password = portal.Password })).Message);

        await admin.Do($"{roles}/{role}/delete");
        Assert.DoesNotContain(await admin.Read<List<RoleView>>(roles), found => found.Name == "Writers");
    }

    [Fact]
    public async Task GuessesAreLimitedAndForeignRequestsRefused()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        using Browser guesser = portal.Browser();

        for (int attempt = 0; attempt < 5; attempt++)
        {
            (HttpStatusCode wrong, _) = await guesser.Call($"{portal.Url}/api/session", new SignInRequest { Email = "admin@example.test", Password = "a wrong password" });
            Assert.Equal(HttpStatusCode.Unauthorized, wrong);
        }

        Assert.Contains("Too many", (await guesser.Post($"{portal.Url}/api/session", new SignInRequest { Email = "admin@example.test", Password = portal.Password })).Message);

        // A change needs the web app's header and to come from the portal's own page.
        foreach ((string? origin, bool header) in new (string?, bool)[] { ("http://evil.test", true), (portal.AppUrl("sample"), true), (null, true), (portal.Url, false) })
        {
            using HttpRequestMessage forged = new(HttpMethod.Post, $"{portal.Url}/api/admin/roles") { Content = JsonContent.Create(new NameRequest { Name = "Sneaky" }) };
            if (origin is not null)
            {
                forged.Headers.Add("Origin", origin);
            }

            if (header)
            {
                forged.Headers.Add("X-Portal", "1");
            }

            Assert.Equal(HttpStatusCode.BadRequest, (await admin.Send(forged)).Status);
        }

        Assert.DoesNotContain(await admin.Read<List<RoleView>>($"{portal.Url}/api/admin/roles"), role => role.Name == "Sneaky");

        (HttpStatusCode refused, _) = await guesser.Call($"{portal.Url}/api/forgot", new EmailRequest { Email = new string('a', 100_000) });
        Assert.True(refused is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge, refused.ToString());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.Get($"http://nothing.portal.test:{portal.Config.Port}/")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/api/users")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guesser.Call($"{portal.Url}/api/account/name", new NameRequest { Name = "x" })).Status);
    }

    [Fact]
    public async Task AForgottenPasswordIsResetByMail()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        string mail = $"{portal.Url}/api/admin/mail";
        string system = $"{portal.Url}/api/admin/system";
        await admin.Do(mail, new MailServer { Host = "127.0.0.1", Port = portal.Smtp.Port, Security = "none", From = "portal@example.test", FromName = "Portal" });
        await admin.Do($"{mail}/test", new EmailRequest { Email = "admin@example.test" });
        Assert.Contains("Portal test message", Assert.Single(portal.Smtp.Messages));

        await admin.Do($"{portal.Url}/api/admin/users", new UserInviteRequest { Email = "sam@example.test" });
        using Browser stranger = portal.Browser();
        Assert.Contains("on its way", (await stranger.Do($"{portal.Url}/api/forgot", new EmailRequest { Email = "sam@example.test" })).Message);

        Stopwatch waited = Stopwatch.StartNew();
        while (portal.Smtp.Messages.Count < 3 && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(100);
        }

        Assert.Equal(3, portal.Smtp.Messages.Count);
        MailView history = await admin.Read<MailView>(mail);
        Assert.True(history.IsSetUp);
        Assert.Contains(history.Recent, row => row.To == "sam@example.test");
        Assert.False((await admin.Read<SystemView>(system)).CanUpdate);
        await admin.Do($"{system}/token", new TokenRequest { Token = "abc_123" });
        Assert.True((await admin.Read<SystemView>(system)).HasToken);
        portal.GitHub.Publish("cjmarkwardt/Portal", "v9.0.0", [1], "Markwardt.Portal");
        Assert.Contains("Checked for updates", (await admin.Do($"{system}/check")).Message);
        Assert.Equal("9.0.0", (await admin.Read<SystemView>(system)).Latest);
    }

    private static string Token(string link)
        => link.Split("token=")[1];
}
