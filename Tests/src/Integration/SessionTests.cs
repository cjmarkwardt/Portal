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
        await using TestPortal portal = await TestPortal.Start(time, modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("fixture");

        time.Advance(TimeSpan.FromDays(200));
        using HttpResponseMessage home = await admin.Http.GetAsync($"{portal.Url}/");
        Assert.Contains(home.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("portal_session=", StringComparison.Ordinal) && cookie.Contains("max-age=34560000", StringComparison.Ordinal));

        // A module can be changed without the password being asked again.
        await admin.Do($"{portal.Url}/api/admin/modules/fixture/settings", new SettingsRequest());
        await admin.Get($"{app}/");
        string before = admin.Handler.CookieContainer.GetCookies(new Uri(app))["portal_app"]!.Value;

        // Much later an opened page goes by way of the portal and back, without stopping there.
        time.Advance(TimeSpan.FromDays(200));
        using HttpRequestMessage navigation = new(HttpMethod.Get, $"{app}/");
        navigation.Headers.Add("Sec-Fetch-Dest", "document");
        navigation.Headers.Accept.ParseAdd("text/html");
        (HttpStatusCode status, string body, Uri address) = await admin.Send(navigation);
        Assert.Equal((HttpStatusCode.OK, $"{app}/"), (status, address.ToString()));
        Assert.Equal("first", body);
        Assert.Contains("admin@example.test", (await admin.Call($"{app}/who")).Body);
        Assert.NotEqual(before, admin.Handler.CookieContainer.GetCookies(new Uri(app))["portal_app"]!.Value);

        // A link for another account does not sign this browser out.
        string link = await portal.Services.GetRequiredService<IAccountService>().MakeLink(await portal.Account("sam@example.test"));
        await admin.Do($"{portal.Url}/api/password", new NewPasswordRequest { Token = link.Split("token=")[1], Password = portal.Password, Again = portal.Password });
        Assert.Equal("admin@example.test", (await admin.Read<MeView>($"{portal.Url}/api/me")).Email);

        await admin.Delete($"{portal.Url}/api/session");
        (_, _, Uri after) = await admin.Get($"{app}/");
        Assert.Equal("/login", after.AbsolutePath);
    }
}
