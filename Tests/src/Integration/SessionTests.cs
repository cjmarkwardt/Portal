namespace Markwardt.Portal.Tests.Integration;

public sealed class SessionTests
{
    [Fact]
    public async Task ASessionLastsUntilItIsEnded()
    {
        using TempFolder folder = new();
        FakeTime time = new();
        Database database = new(folder.File("portal.db"));
        await database.Initialize();
        UserStore users = new(database, time);
        await users.Add(Make.User());
        SessionStore sessions = new(database, time);
        string secret = await sessions.Create("u1");

        Session session = (await sessions.Find(secret))!;
        Assert.False(await sessions.Renew(session));
        Assert.False(sessions.IsAging(session));

        time.Advance(TimeSpan.FromDays(399));
        session = (await sessions.Find(secret))!;
        Assert.True(sessions.IsAging(session));
        Assert.True(await sessions.Renew(session));
        Assert.False(await sessions.Renew((await sessions.Find(secret))!));

        // Another sign-in clears away only what no browser still has a cookie for.
        time.Advance(TimeSpan.FromDays(399));
        await sessions.Create("u1");
        Assert.NotNull(await sessions.Find(secret));
        time.Advance(TimeSpan.FromDays(2));
        await sessions.Create("u1");
        Assert.Null(await sessions.Find(secret));
    }

    [Fact]
    public async Task MonthsLaterNothingAsksForThePasswordUntilSigningOut()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time);
        await portal.Release("v1.0.0");
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("sample");

        time.Advance(TimeSpan.FromDays(200));
        using HttpResponseMessage home = await admin.Http.GetAsync($"{portal.Url}/");
        Assert.Contains(home.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("portal_session=", StringComparison.Ordinal) && cookie.Contains("max-age=34560000", StringComparison.Ordinal));

        // Code can be put on the machine without the password being asked again.
        (_, string installed, _) = await admin.Submit($"{portal.Url}/admin/apps", "/admin/apps", ("repository", "owner/sample"), ("subdomain", "sample"));
        Assert.True(installed.Contains("1.0.0 is installed and running"), installed);
        Assert.DoesNotContain("type=\"password\" id=\"confirm", installed);
        await admin.Get($"{app}/");
        string before = admin.Handler.CookieContainer.GetCookies(new Uri(app))["portal_app"]!.Value;

        // Much later an opened page goes by way of the portal and back, without stopping there.
        time.Advance(TimeSpan.FromDays(200));
        using HttpRequestMessage navigation = new(HttpMethod.Get, $"{app}/");
        navigation.Headers.Add("Sec-Fetch-Dest", "document");
        navigation.Headers.Accept.ParseAdd("text/html");
        (HttpStatusCode status, string body, Uri address) = await admin.Send(navigation);
        Assert.Equal((HttpStatusCode.OK, $"{app}/"), (status, address.ToString()));
        Assert.Contains("admin@example.test", body);
        Assert.NotEqual(before, admin.Handler.CookieContainer.GetCookies(new Uri(app))["portal_app"]!.Value);

        // A link for another account does not sign this browser out.
        string link = await portal.Services.GetRequiredService<IAccountService>().Invite("sam@example.test", []);
        await admin.Submit(link, "/password", ("password", portal.Password), ("again", portal.Password));
        (_, _, Uri still) = await admin.Get($"{portal.Url}/account");
        Assert.Equal("/account", still.AbsolutePath);

        await admin.Submit($"{portal.Url}/logout", "/logout");
        (_, _, Uri after) = await admin.Get($"{app}/");
        Assert.Equal("/login", after.AbsolutePath);
    }
}
