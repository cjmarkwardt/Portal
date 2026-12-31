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

        time.Advance(TimeSpan.FromDays(399));
        session = (await sessions.Find(secret))!;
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
    public async Task MonthsLaterNothingAsksForThePasswordUntilLoggingOut()
    {
        FakeTime time = new();
        await using TestPortal portal = await TestPortal.Start(time, modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("fixture");

        // A visit to any address renews the one cookie, which is set for every address of the domain.
        time.Advance(TimeSpan.FromDays(200));
        using HttpResponseMessage visit = await admin.Http.GetAsync($"{app}/");
        string cookie = Assert.Single(visit.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("portal_session=", cookie);
        Assert.Contains("max-age=34560000", cookie);
        Assert.Contains("domain=portal.test", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);

        time.Advance(TimeSpan.FromDays(200));
        Assert.Contains("admin@example.test", (await admin.Call($"{app}/who")).Body);
        Assert.Equal("admin@example.test", (await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).Email);

        // A link for another account does not log this browser out.
        string link = await portal.Services.GetRequiredService<IAccountService>().MakeLink(await portal.Account("sam@example.test"));
        await admin.Do($"{portal.Url}/_portal/password", new NewPasswordRequest { Token = link.Split("token=")[1], Password = portal.Password, Again = portal.Password });
        Assert.Equal("admin@example.test", (await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).Email);

        // Logging out at one address ends it at all of them.
        await admin.Delete($"{app}/_portal/session");
        Assert.False((await admin.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.Call($"{app}/who")).Status);
    }
}
