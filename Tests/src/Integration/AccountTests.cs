namespace Markwardt.Portal.Tests.Integration;

public sealed class AccountTests
{
    [Fact]
    public async Task InvitedUsersChooseAPasswordAndRolesControlThem()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();

        (_, string invited, _) = await admin.Submit($"{portal.Url}/admin/users", "/admin/users", ("email", "sam@example.test"));
        string link = Regex.Match(invited, "http://[^<\"]+/password\\?token=[0-9a-f]+").Value;
        Assert.NotEmpty(link);

        using Browser sam = portal.Browser();
        (_, string mismatch, _) = await sam.Submit(link, "/password", ("password", portal.Password), ("again", "something else 123"));
        Assert.Contains("differ", mismatch);
        (_, string tooShort, _) = await sam.Submit(link, "/password", ("password", "short"), ("again", "short"));
        Assert.Contains("at least 12", tooShort);
        (_, string saved, _) = await sam.Submit(link, "/password", ("password", portal.Password), ("again", portal.Password));
        Assert.Contains("Password saved", saved);
        (HttpStatusCode used, _, _) = await sam.Get(link);
        Assert.Equal(HttpStatusCode.BadRequest, used);

        using Browser signedIn = await portal.SignedIn("sam@example.test");
        (HttpStatusCode refused, _, _) = await signedIn.Get($"{portal.Url}/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, refused);
        using Browser again = await portal.SignedIn("sam@example.test");

        (_, string changed, _) = await signedIn.Submit($"{portal.Url}/account", "/account/password", ("current", portal.Password), ("password", "a brand new password"), ("again", "a brand new password"));
        Assert.Contains("Password changed", changed);
        (_, string still, _) = await signedIn.Get($"{portal.Url}/account");
        Assert.Contains("sam@example.test", still);
        (_, _, Uri ended) = await again.Get($"{portal.Url}/account");
        Assert.Equal("/login", ended.AbsolutePath);

        using Browser elsewhere = await portal.SignedIn("sam@example.test", "a brand new password");
        await signedIn.Submit($"{portal.Url}/account", "/account/signout");
        (_, _, Uri gone) = await elsewhere.Get($"{portal.Url}/");
        Assert.Equal("/login", gone.AbsolutePath);
    }

    [Fact]
    public async Task AdministratorsManageRolesAndAccounts()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();

        (_, string added, _) = await admin.Submit($"{portal.Url}/admin/roles", "/admin/roles", ("name", "Editors"));
        Assert.Contains("Role added", added);
        string role = Regex.Match(added, "/admin/roles/(\\d+)\"").Groups[1].Value;
        (_, string renamed, _) = await admin.Submit($"{portal.Url}/admin/roles/{role}", $"/admin/roles/{role}/name", ("name", "Writers"));
        Assert.Contains("Writers", renamed);
        (_, string duplicate, _) = await admin.Submit($"{portal.Url}/admin/roles", "/admin/roles", ("name", "writers"));
        Assert.Contains("already exists", duplicate);

        (_, string invited, _) = await admin.Submit($"{portal.Url}/admin/users", "/admin/users", ("email", "sam@example.test"), ("role", role));
        (_, string users, _) = await admin.Get($"{portal.Url}/admin/users");
        Assert.Contains("Writers", users);
        Assert.Contains("Invited", users);
        string sam = Regex.Match(users, "/admin/users/([0-9a-f]+)\">sam@").Groups[1].Value;
        string page = $"{portal.Url}/admin/users/{sam}";

        (_, string email, _) = await admin.Submit(page, $"/admin/users/{sam}/email", ("email", "samuel@example.test"));
        Assert.Contains("samuel@example.test", email);
        (_, string link, _) = await admin.Submit(page, $"/admin/users/{sam}/link");
        Assert.Contains("/password?token=", link);
        (_, string disabled, _) = await admin.Submit(page, $"/admin/users/{sam}/disable");
        Assert.Contains("Disabled", disabled);
        await admin.Submit(page, $"/admin/users/{sam}/enable");
        await admin.Submit(page, $"/admin/users/{sam}/roles");
        (_, string deleted, _) = await admin.Submit(page, $"/admin/users/{sam}/delete");
        Assert.DoesNotContain("samuel@", deleted);

        await admin.Submit($"{portal.Url}/admin/system", "/admin/system/local/off");
        string own = Regex.Match(deleted, "/admin/users/([0-9a-f]+)\">admin@").Groups[1].Value;
        (_, string last, _) = await admin.Submit($"{portal.Url}/admin/users/{own}", $"/admin/users/{own}/delete");
        Assert.Contains("last administrator", last);

        (_, string removed, _) = await admin.Submit($"{portal.Url}/admin/roles/{role}", $"/admin/roles/{role}/delete");
        Assert.DoesNotContain("Writers", removed);
    }

    [Fact]
    public async Task GuessesAreLimitedAndForeignFormsRefused()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        using Browser guesser = portal.Browser();

        for (int attempt = 0; attempt < 5; attempt++)
        {
            (HttpStatusCode wrong, _, _) = await guesser.Submit($"{portal.Url}/login", "/login", ("email", "admin@example.test"), ("password", "a wrong password"));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong);
        }

        (_, string blocked, _) = await guesser.Submit($"{portal.Url}/login", "/login", ("email", "admin@example.test"), ("password", portal.Password));
        Assert.Contains("Too many", blocked);

        using HttpRequestMessage forged = new(HttpMethod.Post, $"{portal.Url}/admin/roles") { Content = new FormUrlEncodedContent([KeyValuePair.Create("name", "Sneaky")]) };
        forged.Headers.Add("Origin", "http://evil.test");
        (HttpStatusCode status, _, _) = await admin.Send(forged);
        Assert.Equal(HttpStatusCode.BadRequest, status);

        using HttpRequestMessage huge = new(HttpMethod.Post, $"{portal.Url}/forgot") { Content = new FormUrlEncodedContent([KeyValuePair.Create("email", new string('a', 100_000))]) };
        (HttpStatusCode refused, _, _) = await guesser.Send(huge);
        Assert.True(refused is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge, refused.ToString());

        (HttpStatusCode unknown, _, _) = await admin.Get($"http://nothing.portal.test:{portal.Config.Port}/");
        Assert.Equal(HttpStatusCode.NotFound, unknown);
        (HttpStatusCode api, _, _) = await admin.Get($"{portal.Url}/api/users");
        Assert.Equal(HttpStatusCode.NotFound, api);
    }

    [Fact]
    public async Task AForgottenPasswordIsResetByMail()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser admin = await portal.Admin();
        await admin.Submit($"{portal.Url}/admin/mail", "/admin/mail", ("host", "127.0.0.1"), ("port", $"{portal.Smtp.Port}"), ("security", "none"), ("user", ""), ("password", ""), ("from", "portal@example.test"), ("fromName", "Portal"));
        (_, string tested, _) = await admin.Submit($"{portal.Url}/admin/mail", "/admin/mail/test", ("to", "admin@example.test"));
        Assert.Contains("Portal test message", Assert.Single(portal.Smtp.Messages));

        await admin.Submit($"{portal.Url}/admin/users", "/admin/users", ("email", "sam@example.test"));
        using Browser stranger = portal.Browser();
        (_, string answer, _) = await stranger.Submit($"{portal.Url}/forgot", "/forgot", ("email", "sam@example.test"));
        Assert.Contains("on its way", answer);

        Stopwatch waited = Stopwatch.StartNew();
        while (portal.Smtp.Messages.Count < 3 && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(100);
        }

        Assert.Equal(3, portal.Smtp.Messages.Count);
        (_, string history, _) = await admin.Get($"{portal.Url}/admin/mail");
        Assert.Contains("sam@example.test", history);
        (_, string system, _) = await admin.Get($"{portal.Url}/admin/system");
        Assert.Contains("Updates need an installed release", system);
        (_, string token, _) = await admin.Submit($"{portal.Url}/admin/system", "/admin/system/token", ("token", "abc_123"));
        Assert.Contains("Remove token", token);
        portal.GitHub.Publish("cjmarkwardt/Portal", "v9.0.0", [1], "Markwardt.Portal");
        (_, string checkedPage, _) = await admin.Submit($"{portal.Url}/admin/system", "/admin/system/check");
        Assert.Contains("Checked for updates", checkedPage);
    }
}
