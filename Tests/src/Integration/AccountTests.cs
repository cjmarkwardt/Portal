namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// What an account and an administrator may and may not do with accounts that are there.
/// </summary>
public sealed class AccountTests
{
    [Fact]
    public async Task AnAccountChangesItsPasswordAndLogsOutEverywhere()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await portal.Account("sam@example.test");
        using Browser sam = await portal.SignedIn("sam@example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.Call($"{portal.Url}/_portal/admin/users")).Status);
        using Browser again = await portal.SignedIn("sam@example.test");

        string next = "a brand new password";
        NewPasswordRequest change = new() { Current = portal.Password, Password = next, Again = next };
        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/_portal/account/password", change with { Current = "a wrong password" })).Message);
        Assert.Contains("differ", (await sam.Post($"{portal.Url}/_portal/account/password", change with { Again = "something else 123" })).Message);
        Assert.Contains("at least 12", (await sam.Post($"{portal.Url}/_portal/account/password", change with { Password = "short", Again = "short" })).Message);
        Assert.Contains("Password changed", (await sam.Do($"{portal.Url}/_portal/account/password", change)).Message);
        Assert.True((await sam.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.False((await again.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.Equal(HttpStatusCode.Unauthorized, (await again.Call($"{portal.Url}/_portal/account/passkeys")).Status);

        using Browser elsewhere = await portal.SignedIn("sam@example.test", next);
        await sam.Do($"{portal.Url}/_portal/session/everywhere");
        Assert.False((await elsewhere.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
    }

    [Fact]
    public async Task AdministratorsManageRolesAndAccounts()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string users = $"{portal.Url}/_portal/admin/users";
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
        string link = (await admin.Do($"{page}/link")).Link!;
        Assert.StartsWith($"{portal.Url}/?dialog=password&token=", link);

        using Browser sam = await portal.SignedIn("sam@example.test");
        await admin.Do($"{page}/disable");
        Assert.Equal(("Disabled", "Samuel"), ((await admin.Read<UserView>(page)).State, (await admin.Read<UserView>(page)).Name));
        Assert.False((await sam.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.Equal(HttpStatusCode.Unauthorized, (await sam.Call($"{portal.Url}/_portal/session", new SignInRequest { Email = "sam@example.test", Password = portal.Password })).Status);
        Assert.Contains("Enable the account", (await admin.Post($"{page}/link")).Message);
        await admin.Do($"{page}/enable");
        using Browser back = await portal.SignedIn("sam@example.test");

        await admin.Do($"{page}/delete");
        Assert.DoesNotContain((await admin.Read<UsersView>(users)).Users, user => user.Id == id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call(page)).Status);

        await admin.Do($"{portal.Url}/_portal/admin/system/local/off");
        string own = (await admin.Read<UsersView>(users)).Users.Single(user => user.Email == "admin@example.test").Id;
        Assert.Contains("last administrator", (await admin.Post($"{users}/{own}/delete")).Message);
        Assert.Contains("last administrator", (await admin.Post($"{users}/{own}/disable")).Message);
        Assert.Contains("last administrator", (await admin.Post($"{users}/{own}/roles", new RolesRequest { Roles = [] })).Message);
        Assert.Contains("last administrator", (await admin.Post($"{portal.Url}/_portal/account/delete", new PasswordRequest { Password = portal.Password })).Message);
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
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/_portal/admin/", StringComparison.Ordinal) == true)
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
            (HttpStatusCode wrong, _) = await guesser.Call($"{portal.Url}/_portal/session", new SignInRequest { Email = "admin@example.test", Password = "a wrong password" });
            Assert.Equal(HttpStatusCode.Unauthorized, wrong);
        }

        Assert.Contains("Too many", (await guesser.Post($"{portal.Url}/_portal/session", new SignInRequest { Email = "admin@example.test", Password = portal.Password })).Message);

        // A change needs the web app's header and to come from the portal's own page.
        SignUpView forgery = new() { ConfirmsEmail = false, MailLimit = 0, AddressLimit = 0 };
        foreach ((string? origin, bool header) in new (string?, bool)[] { ("http://evil.test", true), (portal.AppUrl("dev"), true), (null, true), (portal.Url, false) })
        {
            using HttpRequestMessage forged = new(HttpMethod.Post, $"{portal.Url}/_portal/admin/signup") { Content = JsonContent.Create(forgery) };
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

        Assert.True((await admin.Read<SignUpView>($"{portal.Url}/_portal/admin/signup")).ConfirmsEmail);

        (HttpStatusCode refused, _) = await guesser.Call($"{portal.Url}/_portal/forgot", new EmailRequest { Email = new string('a', 100_000) });
        Assert.True(refused is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge, refused.ToString());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.Get($"http://nothing.portal.test:{portal.Config.Port}/")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/_portal/users")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guesser.Call($"{portal.Url}/_portal/account/name", new NameRequest { Name = "x" })).Status);

        // What earlier portals had for adding users and approving them is gone.
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/_portal/admin/users", new NameRequest { Name = "x" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/_portal/admin/invites")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Call($"{portal.Url}/_portal/admin/roles")).Status);
    }

    [Fact]
    public async Task AForgottenPasswordIsResetByAMailedCode()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        string mail = $"{portal.Url}/_portal/admin/mail";
        string system = $"{portal.Url}/_portal/admin/system";
        await admin.Do(mail, new MailServer { Host = "127.0.0.1", Port = portal.Smtp.Port, Security = "none", From = "portal@example.test", FromName = "Portal" });
        await admin.Do($"{mail}/test", new EmailRequest { Email = "admin@example.test" });
        Assert.Contains("Portal test message", Assert.Single(portal.Smtp.Messages));

        await portal.Account("sam@example.test");
        using Browser old = await portal.SignedIn("sam@example.test");
        using Browser asker = portal.Browser();
        using Browser stranger = portal.Browser();
        Reply answer = await asker.Do($"{portal.Url}/_portal/forgot", new EmailRequest { Email = "sam@example.test" });
        Assert.Contains("mailed a code", answer.Message);
        Assert.True(answer.NeedsCode);
        Assert.Equal(answer, await stranger.Do($"{portal.Url}/_portal/forgot", new EmailRequest { Email = "nobody@example.test" }));
        Assert.Equal(answer, await stranger.Do($"{portal.Url}/_portal/forgot", new EmailRequest { Email = "admin@example.test" }));

        string code = await portal.Smtp.Code("sam@example.test");
        string next = "a brand new password";
        ResetRequest reset = new() { Code = code, Password = next, Again = next };
        Assert.Contains("differ", (await asker.Post($"{portal.Url}/_portal/forgot/code", reset with { Again = "something else 123" })).Message);
        Assert.Contains("at least 12", (await asker.Post($"{portal.Url}/_portal/forgot/code", reset with { Password = "short", Again = "short" })).Message);
        Assert.Contains("Password saved", (await asker.Do($"{portal.Url}/_portal/forgot/code", reset)).Message);
        Assert.Contains("no longer works", (await asker.Post($"{portal.Url}/_portal/forgot/code", reset)).Message);
        Assert.False((await old.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        using Browser sam = await portal.SignedIn("sam@example.test", next);

        MailView history = await admin.Read<MailView>(mail);
        Assert.True(history.IsSetUp);
        Assert.Equal(["sam@example.test"], history.Recent.Select(row => row.To));

        // What was sent is not kept, as it held a code.
        Assert.Equal(0, await portal.Services.GetRequiredService<IDatabase>().Scalar<long>("SELECT COUNT(*) FROM mail WHERE status = 'sent' AND (text IS NOT NULL OR html IS NOT NULL)"));
        Assert.False((await admin.Read<SystemView>(system)).CanUpdate);
        portal.GitHub.Publish("cjmarkwardt/Portal", "v9.0.0", [1], "Markwardt.Portal");
        Assert.Contains("Checked for updates", (await admin.Do($"{system}/check")).Message);
        Assert.Equal("9.0.0", (await admin.Read<SystemView>(system)).Latest);
    }

    [Theory]
    [InlineData("admin@example.test")]
    [InlineData("free@example.test")]
    public async Task EndingACodeDoesNotTellWhetherItsAddressHadAnAccount(string address)
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await portal.SetUpMail();
        await portal.Account("sam@example.test", "Sam");
        using Browser sam = await portal.SignedIn("sam@example.test");
        await sam.Do($"{portal.Url}/_portal/account/email", new ChangeEmailRequest { Email = address, Password = portal.Password });
        string next = "a brand new password";

        await sam.Do($"{portal.Url}/_portal/account/password", new NewPasswordRequest { Current = portal.Password, Password = next, Again = next });

        Assert.Equal("That code is wrong.", (await sam.Post($"{portal.Url}/_portal/account/email/code", new CodeRequest { Code = "000000" })).Message);
    }

    [Fact]
    public async Task UsersLookAfterTheirOwnAccount()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        string id = await portal.Account("sam@example.test", "Sam");
        using Browser sam = await portal.SignedIn("sam@example.test");
        string page = $"{portal.Url}/_portal/admin/users/{id}";
        await admin.Do($"{page}/verify", new VerifyRequest { Verified = true, Name = "Sam" });

        // A verification is of a name, so it goes when that changes.
        await sam.Do($"{portal.Url}/_portal/account/name", new NameRequest { Name = "Sam" });
        Assert.True((await sam.Read<MeView>($"{portal.Url}/_portal/viewer")).IsVerified);
        await portal.Account("lee@example.test", "Lee");
        Assert.Contains("taken", (await sam.Post($"{portal.Url}/_portal/account/name", new NameRequest { Name = "lee" })).Message);
        await sam.Do($"{portal.Url}/_portal/account/name", new NameRequest { Name = "Samantha" });
        MeView renamed = await sam.Read<MeView>($"{portal.Url}/_portal/viewer");
        Assert.Equal(("Samantha", false), (renamed.Name, renamed.IsVerified));

        ChangeEmailRequest move = new() { Email = "new@example.test", Password = portal.Password };
        Assert.Contains("Mail is not set up", (await sam.Post($"{portal.Url}/_portal/account/email", move)).Message);
        await portal.SetUpMail();
        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/_portal/account/email", move with { Password = "a wrong password" })).Message);
        // Another's address is answered the same, and nothing is mailed to it.
        Reply refused = await sam.Do($"{portal.Url}/_portal/account/email", move with { Email = "admin@example.test" });
        Reply answer = await sam.Do($"{portal.Url}/_portal/account/email", move);
        Assert.Equal(refused, answer);
        Assert.True(answer.NeedsCode);
        await portal.Smtp.Receive("sam@example.test", "Your address is being changed");
        CodeRequest entered = new() { Code = await portal.Smtp.Code("new@example.test") };
        Assert.DoesNotContain(portal.Smtp.Messages, message => message.Contains("To: admin@example.test", StringComparison.Ordinal));

        // The code is of no use to another account, or to the same one in another browser.
        Assert.Contains("no longer works", (await admin.Post($"{portal.Url}/_portal/account/email/code", entered)).Message);
        using Browser elsewhere = await portal.SignedIn("sam@example.test");
        Assert.Contains("no longer works", (await elsewhere.Post($"{portal.Url}/_portal/account/email/code", entered)).Message);
        Assert.Equal("sam@example.test", (await sam.Read<MeView>($"{portal.Url}/_portal/viewer")).Email);
        await sam.Do($"{portal.Url}/_portal/account/email/code", entered);
        Assert.Equal("new@example.test", (await sam.Read<MeView>($"{portal.Url}/_portal/viewer")).Email);

        Assert.Contains("wrong", (await sam.Post($"{portal.Url}/_portal/account/delete", new PasswordRequest { Password = "a wrong password" })).Message);
        Assert.Null((await sam.Do($"{portal.Url}/_portal/account/delete", new PasswordRequest { Password = portal.Password })).Url);
        Assert.False((await sam.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.DoesNotContain((await admin.Read<UsersView>($"{portal.Url}/_portal/admin/users")).Users, user => user.Id == id);
    }

    [Fact]
    public async Task WhoSharesANameFromBeforeNamesWereUniqueIsAskedForAnother()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Account("first@example.test", "Sam");
        await portal.Account("second@example.test", "sam");
        using Browser first = await portal.SignedIn("first@example.test");
        using Browser second = await portal.SignedIn("second@example.test");

        Assert.False((await first.Read<MeView>($"{portal.Url}/_portal/viewer")).NeedsName);
        Assert.True((await second.Read<MeView>($"{portal.Url}/_portal/viewer")).NeedsName);
        await first.Do($"{portal.Url}/_portal/account/name", new NameRequest { Name = "Sam" });
        Assert.Contains("taken", (await second.Post($"{portal.Url}/_portal/account/name", new NameRequest { Name = "Sam" })).Message);
        await second.Do($"{portal.Url}/_portal/account/name", new NameRequest { Name = "Sim" });
        Assert.False((await second.Read<MeView>($"{portal.Url}/_portal/viewer")).NeedsName);
    }

    [Fact]
    public async Task ModulesSeeOnlyActiveAccountsAndHearOfDisabledOnes()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string id = await portal.Account("sam@example.test", "Sam", new HeldRole("fixture", "reporter"));
        IPortal module = portal.Services.GetRequiredService<IModulePortals>().Create("fixture");
        using Browser sam = await portal.SignedIn("sam@example.test");
        await sam.Get($"{portal.AppUrl("fixture")}/");

        PortalUser seen = (await module.Users.Get(id))!;
        Assert.Equal(("Sam", false), (seen.Name, seen.IsDisabled));
        Assert.Equal(["reports"], seen.Permissions);
        Assert.Contains(await module.Users.List(), user => user.Id == id);

        await admin.Do($"{portal.Url}/_portal/admin/users/{id}/disable");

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
