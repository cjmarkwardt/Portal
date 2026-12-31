namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// The addresses the one web app answers at, and what keeps one of them from acting at another.
/// </summary>
public sealed class SiteTests
{
    [Fact]
    public async Task APageIsTheWebAppForAnyoneAndTheApiRefuses()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser visitor = portal.Browser();
        string app = portal.AppUrl("fixture");

        // Wherever a page is asked for, and whatever dialog it asks for, the answer is the web app at that address.
        foreach (string page in (string[])[$"{portal.Url}/?dialog=admin&at=users", $"{portal.Url}/?dialog=password&token=x", $"{app}/", $"{app}/reports", $"{app}/?dialog=invite&code=x", $"{portal.AppUrl("open")}/?dialog=account"])
        {
            (HttpStatusCode status, string body, Uri address) = await visitor.Get(page);
            Assert.Equal((HttpStatusCode.OK, page), (status, address.ToString()));
            Assert.Contains("blazor.webassembly", body);
        }

        foreach (string api in (string[])[$"{portal.Url}/_portal/admin/users", $"{portal.Url}/_portal/account/passkeys", $"{app}/who"])
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.Call(api)).Status);
        }
    }

    [Fact]
    public async Task WhoIsLookingSaysWhetherTheModuleAtTheAddressMayBeOpened()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        await portal.Account("sam@example.test");
        using Browser sam = await portal.SignedIn("sam@example.test");
        using Browser visitor = portal.Browser();
        string app = portal.AppUrl("fixture");

        MeView outside = await visitor.Read<MeView>($"{app}/_portal/viewer");
        Assert.Equal(("Fixture", false), (outside.Module, outside.MayOpen));
        Assert.False((await sam.Read<MeView>($"{app}/_portal/viewer")).MayOpen);
        Assert.True((await admin.Read<MeView>($"{app}/_portal/viewer")).MayOpen);
        Assert.True((await visitor.Read<MeView>($"{portal.AppUrl("open")}/_portal/viewer")).MayOpen);
        MeView own = await visitor.Read<MeView>($"{portal.Url}/_portal/viewer");
        Assert.Equal((null, true), (own.Module, own.MayOpen));
    }

    [Fact]
    public async Task AnOpenPageCanTellWhichVersionTheServerRuns()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser visitor = portal.Browser();

        BootView boot = await visitor.Read<BootView>($"{portal.Url}/_portal/boot");
        JsonElement ping = await visitor.Read<JsonElement>($"{portal.Url}/_portal/ping");

        Assert.NotEmpty(boot.Version);
        Assert.Equal(boot.Version, ping.GetProperty("version").GetString());
    }

    [Fact]
    public async Task TheBareDomainLeadsToWwwAndOtherNamesToNothing()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser visitor = portal.Browser();
        visitor.Handler.AllowAutoRedirect = false;
        int port = portal.Config.Port;

        using HttpResponseMessage bare = await visitor.Http.GetAsync($"http://portal.test:{port}/privacy?from=a%20link");
        Assert.Equal(HttpStatusCode.PermanentRedirect, bare.StatusCode);
        Assert.Equal($"{portal.Url}/privacy?from=a%20link", bare.Headers.Location!.OriginalString);

        foreach (string url in (string[])[$"{portal.AppUrl("nothing")}/", $"{portal.AppUrl("nothing")}/_portal/viewer", $"http://deeper.fixture.portal.test:{port}/", $"http://other.test:{port}/"])
        {
            Assert.Equal(HttpStatusCode.NotFound, (await visitor.Get(url)).Status);
        }
    }

    [Fact]
    public async Task AModulesPathsAnswerAtItsOwnAddressAlone()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();

        Assert.Equal("reports", (await admin.Get($"{portal.AppUrl("fixture")}/reports")).Body);
        foreach (string host in (string[])[portal.Url, portal.AppUrl("open")])
        {
            (HttpStatusCode status, string body, _) = await admin.Get($"{host}/reports");

            // The web app, which says there is no such page.
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains("blazor.webassembly", body);
        }
    }

    [Fact]
    public async Task NoOtherAddressActsWithTheLogin()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("fixture");
        string[] foreign = [portal.Url, portal.AppUrl("open"), portal.AppUrl("another-program"), "http://evil.test", "null"];

        // A module's own change.
        foreach (string origin in foreign)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(admin, $"{app}/visit", origin)).Status);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await Send(admin, $"{app}/visit", null)).Status);
        Assert.Equal((HttpStatusCode.OK, "1"), await Send(admin, $"{app}/visit", app));

        // The portal's, at a module's address and at its own, which needs the web app's header as well.
        string name = $"{app}/_portal/account/name";
        foreach (string origin in foreign)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, name, origin, true)).Status);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, name, app)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, $"{portal.Url}/_portal/account/name", app, true)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(admin, name, app, true)).Status);

        // Nor can another site log a browser in.
        using Browser visitor = portal.Browser();
        using HttpRequestMessage login = new(HttpMethod.Post, $"{app}/_portal/session") { Content = JsonContent.Create(new SignInRequest { Email = "admin@example.test", Password = portal.Password }) };
        login.Headers.Add("X-Portal", "1");
        login.Headers.Add("Origin", portal.Url);
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.Send(login)).Status);
        Assert.False((await visitor.Read<MeView>($"{app}/_portal/viewer")).SignedIn);

        // Without the cookie there is nothing to borrow, so a program needs no origin.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(visitor, $"{app}/visit", null)).Status);
    }

    private static async Task<(HttpStatusCode Status, string Body)> Send(Browser browser, string url, string? origin, bool header = false)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = JsonContent.Create(new NameRequest { Name = "Ada" }) };
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (header)
        {
            request.Headers.Add("X-Portal", "1");
        }

        (HttpStatusCode status, string body, _) = await browser.Send(request);
        return (status, body);
    }
}
