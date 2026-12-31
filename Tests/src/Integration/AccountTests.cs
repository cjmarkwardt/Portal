namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// What an account and an administrator may and may not do with accounts that are there.
/// </summary>
public sealed class AccountTests
{
    [Fact]
    public async Task AnAccountChangesItsPasswordAndSignsOutEverywhere()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await portal.Account("sam@example.test");
        using Browser sam = await portal.SignedIn("sam@example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.Call($"{portal.Url}/api/admin/users")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.Get($"{portal.Url}/admin/users")).Status);
        using Browser again = await portal.SignedIn("sam@example.test");

        string next = "a brand new password";
        NewPasswordRequest change = new() { Current = portal.Password, Password = next, Again = next };
        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/api/account/password", change with { Current = "a wrong password" })).Message);
        Assert.Contains("differ", (await sam.Post($"{portal.Url}/api/account/password", change with { Again = "something else 123" })).Message);
        Assert.Contains("at least 12", (await sam.Post($"{portal.Url}/api/account/password", change with { Password = "short", Again = "short" })).Message);
        Assert.Contains("Password changed", (await sam.Do($"{portal.Url}/api/account/password", change)).Message);
        Assert.True((await sam.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.False((await again.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.Equal("/login", (await again.Get($"{portal.Url}/account")).Address.AbsolutePath);

        using Browser elsewhere = await portal.SignedIn("sam@example.test", next);
        Assert.Equal("/login", (await sam.Do($"{portal.Url}/api/session/everywhere")).Url);
        Assert.False((await elsewhere.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
    }

    [Fact]
    public async Task AdministratorsManageRolesAndAccounts()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string users = $"{portal.Url}/api/admin/users";
        string id = await portal.Account("sam@example.test", "Sam");
        string page = $"{users}/{id}";

        UserView shown = await admin.Read<UserView>(page);
        Assert.Equal(["Portal", "Fixture"], shown.Offered.Select(group => group.Name));
        Assert.Equal(["Reader", "Reporter"], shown.Offered[1].Roles.Select(role => role.Name));
        await admin.Do($"{page}/roles", new RolesRequest { Roles = [new HeldRoleView { Module = string.Empty, Id = "verifier" }, new HeldRoleView { Module = "fixture", Id = "reader" }] });
        UserRow row = (await admin.Read<UsersView>(users)).Users.Single(user => user.Email == "sam@example.test");
        Assert.Equal(("Sam", "Verifier, Reader", "Active", false), (row.Name, row.Roles, row.State, row.IsVerified));

        await admin.Do($"{page}/email", new EmailRequest { Email = "samuel@example.test" });
        await admin.Do($"{page}/name", new NameRequest { Name = "Samuel" });
        await portal.Account("lee@example.test", "Lee");
        Assert.Contains("taken", (await admin.Post($"{page}/name", new NameRequest { Name = "LEE" })).Message);
        await admin.Do($"{page}/verify", new VerifyRequest { Verified = true, Name = "Samuel" });
        shown = await admin.Read<UserView>(page);
        Assert.Equal(("samuel@example.test", "Samuel", true), (shown.Email, shown.Name, shown.IsVerified));
        await admin.Do($"{page}/email", new EmailRequest { Email = "sam@example.test" });
        Assert.False((await admin.Read<UserView>(page)).IsVerified);
        Assert.Contains("/password?token=", (await admin.Do($"{page}/link")).Link);

        using Browser sam = await portal.SignedIn("sam@example.test");
        await admin.Do($"{page}/disable");
        Assert.Equal(("Disabled", "Samuel"), ((await admin.Read<UserView>(page)).State, (await admin.Read<UserView>(page)).Name));
        Assert.False((await sam.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.Equal(HttpStatusCode.Unauthorized, (await sam.Call($"{portal.Url}/api/session", new SignInRequest { Email = "sam@example.test", Password = portal.Password })).Status);
        Assert.Contains("Enable the account", (await admin.Post($"{page}/link")).Message);
        await admin.Do($"{page}/enable");
        using Browser back = await portal.SignedIn("sam@example.test");

        Assert.Equal("/admin/users", (await admin.Do($"{page}/delete")).Url);
        Assert.DoesNotContain((await admin.Read<UsersView>(users)).Users, user => user.Id == id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call(page)).Status);

        await admin.Do($"{portal.Url}/api/admin/system/local/off");
        string own = (await admin.Read<UsersView>(users)).Users.Single(user => user.Email == "admin@example.test").Id;
        Assert.Contains("last administrator", (await admin.Post($"{users}/{own}/delete")).Message);
        Assert.Contains("last administrator", (await admin.Post($"{users}/{own}/disable")).Message);
        Assert.Contains("last administrator", (await admin.Post($"{users}/{own}/roles", new RolesRequest { Roles = [] })).Message);
        Assert.Contains("last administrator", (await admin.Post($"{portal.Url}/api/account/delete", new PasswordRequest { Password = portal.Password })).Message);
    }

    [Fact]
    public async Task ANewAccountReachesNothingOfTheAdministration()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        await portal.Account("sam@example.test", "Sam");
        using Browser sam = await portal.SignedIn("sam@example.test");
        using Browser visitor = portal.Browser();

        (string Method, string Path)[] routes = [.. portal.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/admin/", StringComparison.Ordinal) == true)
            .SelectMany(endpoint => endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods, (endpoint, method) => (method, endpoint.RoutePattern.RawText!))];
        Assert.True(routes.Length > 20, routes.Length.ToString());

        foreach ((string method, string route) in routes)
        {
            string path = route.Replace("{id:long}", "1").Replace("{id}", "fixture");
            foreach ((Browser browser, HttpStatusCode expected) in new[] { (sam, HttpStatusCode.Forbidden), (visitor, HttpStatusCode.Unauthorized) })
            {
                using HttpRequestMessage request = new(new HttpMethod(method), $"{portal.Url}{path}");
                request.Headers.Add("Origin", portal.Url);
                request.Headers.Add("X-Portal", "1");
                if (method == "POST")
                {
                    request.Content = JsonContent.Create(new { });
                }

                HttpStatusCode status = (await browser.Send(request)).Status;
                Assert.True(status == expected, $"{method} {path}: {status}, not {expected}");
            }
        }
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
        SignUpView forgery = new() { ConfirmsEmail = false, MailLimit = 0, AddressLimit = 0 };
        foreach ((string? origin, bool header) in new (string?, bool)[] { ("http://evil.test", true), (portal.AppUrl("dev"), true), (null, true), (portal.Url, false) })
        {
            using HttpRequestMessage forged = new(HttpMethod.Post, $"{portal.Url}/api/admin/signup") { Content = JsonContent.Create(forgery) };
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

        Assert.True((await admin.Read<SignUpView>($"{portal.Url}/api/admin/signup")).ConfirmsEmail);

        (HttpStatusCode refused, _) = await guesser.Call($"{portal.Url}/api/forgot", new EmailRequest { Email = new string('a', 100_000) });
        Assert.True(refused is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge, refused.ToString());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.Get($"http://nothing.portal.test:{portal.Config.Port}/")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/api/users")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guesser.Call($"{portal.Url}/api/account/name", new NameRequest { Name = "x" })).Status);

        // What earlier portals had for adding users and approving them is gone.
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/api/admin/users", new NameRequest { Name = "x" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/api/admin/invites")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/api/admin/roles")).Status);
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

        await portal.Account("sam@example.test");
        using Browser old = await portal.SignedIn("sam@example.test");
        using Browser stranger = portal.Browser();
        string answer = (await stranger.Do($"{portal.Url}/api/forgot", new EmailRequest { Email = "sam@example.test" })).Message!;
        Assert.Contains("on its way", answer);
        Assert.Equal(answer, (await stranger.Do($"{portal.Url}/api/forgot", new EmailRequest { Email = "nobody@example.test" })).Message);
        Assert.Equal(answer, (await stranger.Do($"{portal.Url}/api/forgot", new EmailRequest { Email = "admin@example.test" })).Message);

        string token = Regex.Match(await portal.Smtp.Receive("sam@example.test", "/password?token="), "/password\\?token=([A-Za-z0-9_-]+)").Groups[1].Value;
        Assert.Equal("sam@example.test", (await stranger.Read<LinkView>($"{portal.Url}/api/password?token={token}")).Email);
        string next = "a brand new password";
        Assert.Contains("Password saved", (await stranger.Do($"{portal.Url}/api/password", new NewPasswordRequest { Token = token, Password = next, Again = next })).Message);
        Assert.Equal(HttpStatusCode.BadRequest, (await stranger.Call($"{portal.Url}/api/password?token={token}")).Status);
        Assert.False((await old.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        using Browser sam = await portal.SignedIn("sam@example.test", next);

        MailView history = await admin.Read<MailView>(mail);
        Assert.True(history.IsSetUp);
        Assert.Equal(["sam@example.test"], history.Recent.Select(row => row.To));
        Assert.False((await admin.Read<SystemView>(system)).CanUpdate);
        portal.GitHub.Publish("cjmarkwardt/Portal", "v9.0.0", [1], "Markwardt.Portal");
        Assert.Contains("Checked for updates", (await admin.Do($"{system}/check")).Message);
        Assert.Equal("9.0.0", (await admin.Read<SystemView>(system)).Latest);
    }

    [Fact]
    public async Task UsersLookAfterTheirOwnAccount()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        string id = await portal.Account("sam@example.test", "Sam");
        using Browser sam = await portal.SignedIn("sam@example.test");
        string page = $"{portal.Url}/api/admin/users/{id}";
        await admin.Do($"{page}/verify", new VerifyRequest { Verified = true, Name = "Sam" });

        // A verification is of a name, so it goes when that changes.
        await sam.Do($"{portal.Url}/api/account/name", new NameRequest { Name = "Sam" });
        Assert.True((await sam.Read<MeView>($"{portal.Url}/api/me")).IsVerified);
        await portal.Account("lee@example.test", "Lee");
        Assert.Contains("taken", (await sam.Post($"{portal.Url}/api/account/name", new NameRequest { Name = "lee" })).Message);
        await sam.Do($"{portal.Url}/api/account/name", new NameRequest { Name = "Samantha" });
        MeView renamed = await sam.Read<MeView>($"{portal.Url}/api/me");
        Assert.Equal(("Samantha", false), (renamed.Name, renamed.IsVerified));

        ChangeEmailRequest move = new() { Email = "new@example.test", Password = portal.Password };
        Assert.Contains("Mail is not set up", (await sam.Post($"{portal.Url}/api/account/email", move)).Message);
        await portal.SetUpMail();
        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/api/account/email", move with { Password = "a wrong password" })).Message);
        string answer = (await sam.Do($"{portal.Url}/api/account/email", move)).Message!;
        await portal.Smtp.Receive("sam@example.test", "Your address is being changed");
        string token = Regex.Match(await portal.Smtp.Receive("new@example.test", "/email?token="), "/email\\?token=([A-Za-z0-9_-]+)").Groups[1].Value;

        // Another's address is answered the same, and the link is of no use to another account.
        Assert.Equal(answer, (await sam.Do($"{portal.Url}/api/account/email", move with { Email = "admin@example.test" })).Message);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Call($"{portal.Url}/api/email?token={token}")).Status);
        Assert.Equal("sam@example.test", (await sam.Read<MeView>($"{portal.Url}/api/me")).Email);
        Assert.Equal("new@example.test", (await sam.Read<EmailChangeView>($"{portal.Url}/api/email?token={token}")).Email);
        await sam.Do($"{portal.Url}/api/email", new TokenRequest { Token = token });
        Assert.Equal("new@example.test", (await sam.Read<MeView>($"{portal.Url}/api/me")).Email);

        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/api/account/delete", new PasswordRequest { Password = "a wrong password" })).Message);
        Assert.Equal("/login", (await sam.Do($"{portal.Url}/api/account/delete", new PasswordRequest { Password = portal.Password })).Url);
        Assert.False((await sam.Read<MeView>($"{portal.Url}/api/me")).SignedIn);
        Assert.DoesNotContain((await admin.Read<UsersView>($"{portal.Url}/api/admin/users")).Users, user => user.Id == id);
    }

    [Fact]
    public async Task WhoSharesANameFromBeforeNamesWereUniqueIsAskedForAnother()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Account("first@example.test", "Sam");
        await portal.Account("second@example.test", "sam");
        using Browser first = await portal.SignedIn("first@example.test");
        using Browser second = await portal.SignedIn("second@example.test");

        Assert.False((await first.Read<MeView>($"{portal.Url}/api/me")).NeedsName);
        Assert.True((await second.Read<MeView>($"{portal.Url}/api/me")).NeedsName);
        await first.Do($"{portal.Url}/api/account/name", new NameRequest { Name = "Sam" });
        Assert.Contains("taken", (await second.Post($"{portal.Url}/api/account/name", new NameRequest { Name = "Sam" })).Message);
        await second.Do($"{portal.Url}/api/account/name", new NameRequest { Name = "Sim" });
        Assert.False((await second.Read<MeView>($"{portal.Url}/api/me")).NeedsName);
    }

    [Fact]
    public async Task ModulesSeeOnlyActiveAccountsAndHearOfDisabledOnes()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string id = await portal.Account("sam@example.test", "Sam", new HeldRole("fixture", "reporter"));
        IPortal module = portal.Services.GetRequiredService<IModulePortals>().Create("fixture", Path.Combine(portal.Config.DataFolder, "apps", "fixture", "data"));
        using Browser sam = await portal.SignedIn("sam@example.test");
        await sam.Get($"{portal.AppUrl("fixture")}/");

        PortalUser seen = (await module.Users.Get(id))!;
        Assert.Equal(("Sam", false), (seen.Name, seen.IsDisabled));
        Assert.Equal(["reports"], seen.Permissions);
        Assert.Contains(await module.Users.List(), user => user.Id == id);

        await admin.Do($"{portal.Url}/api/admin/users/{id}/disable");

        PortalUser disabled = (await module.Users.Get(id))!;
        Assert.Equal(("Sam", true), (disabled.Name, disabled.IsDisabled));
        Assert.Empty(disabled.Permissions);
        Assert.Empty(disabled.Roles);
        Assert.DoesNotContain(await module.Users.List(), user => user.Id == id);
        Assert.Null(await module.Users.Get("nobody"));
        string heard = Path.Combine(portal.Config.DataFolder, "apps", "fixture", "data", "disabled");
        Assert.Equal([$"{id} True"], await File.ReadAllLinesAsync(heard));
    }
}
