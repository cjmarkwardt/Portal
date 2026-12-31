namespace Markwardt.Portal.Tests.Integration;

public sealed class ModuleTests
{
    [Fact]
    public async Task AModuleIsUsedAndSetUpByThoseWhoMayDoSo()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string modules = $"{portal.Url}/_portal/admin/modules";
        string page = $"{modules}/fixture";
        string app = portal.AppUrl("fixture");

        ModulesView view = await admin.Read<ModulesView>(modules);
        Assert.Equal([("Fixture", "Running"), ("Open", "Running")], view.Modules.Select(module => (module.Name, module.State)));
        Assert.Contains("Started with portal", await portal.Services.GetRequiredService<IAppManager>().Log("fixture"));

        // The one login of the portal holds at the module's address, with no way past www.
        (HttpStatusCode home, string body, Uri address) = await admin.Get($"{app}/");
        Assert.Equal((HttpStatusCode.OK, "first", $"{app}/"), (home, body, address.ToString()));
        JsonElement seen = await admin.Read<JsonElement>($"{app}/who");
        Assert.Equal("admin@example.test", seen.GetProperty("email").GetString());
        Assert.Equal(portal.Url, seen.GetProperty("portalUrl").GetString());
        Assert.Equal(app, seen.GetProperty("appUrl").GetString());

        using Browser visitor = portal.Browser();
        Assert.Equal("anonymous", (await visitor.Get($"{app}/open")).Body);

        // A page is the web app, which asks for a login at the same address; the module never sees the request.
        (HttpStatusCode asked, string shell, Uri stayed) = await visitor.Get($"{app}/reports");
        Assert.Equal((HttpStatusCode.OK, $"{app}/reports"), (asked, stayed.ToString()));
        Assert.Contains("blazor.webassembly", shell);
        using HttpResponseMessage api = await visitor.Http.GetAsync($"{app}/who");
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);

        using HttpRequestMessage claims = new(HttpMethod.Get, $"{app}/request");
        claims.Headers.Add("CF-Connecting-IP", "203.0.113.9");
        JsonElement request = JsonDocument.Parse((await admin.Send(claims)).Body).RootElement;
        Assert.Equal("203.0.113.9", request.GetProperty("client").GetString());

        Assert.Equal("1", await Visit(admin, app));

        // Settings are seen at once, without a restart, and a secret is never shown again.
        await admin.Do($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["word"] = "second", ["api-key"] = "secret value" } });
        Assert.Equal("second", (await admin.Get($"{app}/")).Body);
        Assert.Equal("2", await Visit(admin, app));
        Assert.Single(await File.ReadAllLinesAsync(Path.Combine(portal.Config.DataFolder, "apps", "fixture", "data", "starts")));
        SettingView key = (await admin.Read<ModuleDetail>(page)).Settings.Single(setting => setting.Id == "api-key");
        Assert.Equal((string.Empty, true, true), (key.Value, key.IsSet, key.IsSecret));
        Assert.DoesNotContain("secret value", (await admin.Call(page)).Body);

        // Roles decide who gets in and what they may do there.
        string id = await portal.Account("sam@example.test");
        string roles = $"{portal.Url}/_portal/admin/users/{id}/roles";
        using Browser sam = await portal.SignedIn("sam@example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.Call($"{app}/")).Status);
        Assert.Contains("blazor.webassembly", (await sam.Get($"{app}/")).Body);
        await admin.Do(roles, new RolesRequest { Roles = [new HeldRoleView { Module = "fixture", Id = "reader" }] });
        Assert.Equal(HttpStatusCode.OK, (await sam.Get($"{app}/")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.Call($"{app}/reports")).Status);
        await admin.Do(roles, new RolesRequest { Roles = [new HeldRoleView { Module = "fixture", Id = "reporter" }] });
        Assert.Equal(HttpStatusCode.OK, (await sam.Get($"{app}/reports")).Status);
        Assert.Contains("no such role", (await admin.Post(roles, new RolesRequest { Roles = [new HeldRoleView { Module = "fixture", Id = "access" }] })).Message);

        // A WebSocket using the login is only opened by the module's own pages, and ends with the login.
        foreach (string? origin in (string?[])[null, portal.Url, portal.AppUrl("open"), "http://evil.test"])
        {
            await Assert.ThrowsAsync<WebSocketException>(() => Connect(sam, app, origin));
        }

        using ClientWebSocket socket = await Connect(sam, app, app);
        await socket.SendAsync("ping"u8.ToArray(), WebSocketMessageType.Text, true, default);
        byte[] buffer = new byte[16];
        WebSocketReceiveResult echoed = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), default);
        Assert.Equal("ping", Encoding.UTF8.GetString(buffer, 0, echoed.Count));
        await sam.Delete($"{portal.Url}/_portal/session");
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<WebSocketException>(() => socket.ReceiveAsync(new ArraySegment<byte>(buffer), limit.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, (await sam.Call($"{app}/")).Status);
    }

    [Fact]
    public async Task ADisabledModuleIsClosedUntilItIsEnabledAgain()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string page = $"{portal.Url}/_portal/admin/modules/fixture";
        string app = portal.AppUrl("fixture");
        string starts = Path.Combine(portal.Config.DataFolder, "apps", "fixture", "data", "starts");
        Assert.Equal("1", await Visit(admin, app));

        await admin.Do($"{page}/disable");

        ModuleDetail disabled = await admin.Read<ModuleDetail>(page);
        Assert.Equal(("Disabled", false), (disabled.Module.State, disabled.IsEnabled));
        (HttpStatusCode closed, string body, _) = await admin.Get($"{app}/");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, closed);
        Assert.Contains("is disabled", body);
        (HttpStatusCode api, string refused) = await admin.Call($"{app}/who");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, api);
        Assert.Contains("is disabled", refused);

        // The portal's own API and pages still answer at its address.
        Assert.True((await admin.Read<MeView>($"{app}/_portal/viewer")).SignedIn);
        Assert.Contains("blazor.webassembly", (await admin.Get($"{app}/?dialog=account")).Body);

        await portal.Restart();
        Assert.False(portal.Services.GetRequiredService<IAppManager>().IsRunning("fixture"));
        Assert.Single(await File.ReadAllLinesAsync(starts));

        await admin.Do($"{page}/enable");
        Assert.Equal("2", await Visit(admin, app));
        Assert.Equal(2, (await File.ReadAllLinesAsync(starts)).Length);
    }

    [Fact]
    public async Task AModuleIsMovedToAnySubdomainThatReachesThePortal()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string page = $"{portal.Url}/_portal/admin/modules/fixture";
        string open = $"{portal.Url}/_portal/admin/modules/open";
        string before = portal.AppUrl("fixture");
        string after = portal.AppUrl("demo");

        Assert.Contains("already in use", (await admin.Post($"{page}/subdomain", new SubdomainRequest { Subdomain = "portal" })).Message);
        Assert.Contains("already in use", (await admin.Post($"{page}/subdomain", new SubdomainRequest { Subdomain = "open" })).Message);
        Assert.Contains("letters, digits", (await admin.Post($"{page}/subdomain", new SubdomainRequest { Subdomain = "no_good" })).Message);
        portal.Reachability.Setup(r => r.Reaches(portal.AppUrl("demo"), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        Assert.Contains("does not reach", (await admin.Post($"{page}/subdomain", new SubdomainRequest { Subdomain = "demo" })).Message);
        Assert.Equal("fixture", (await admin.Read<ModuleDetail>(page)).Subdomain);

        portal.Reachability.Setup(r => r.Reaches(portal.AppUrl("demo"), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        await admin.Do($"{page}/subdomain", new SubdomainRequest { Subdomain = "Demo" });
        Assert.Equal(HttpStatusCode.OK, (await admin.Get($"{after}/")).Status);

        // The old name goes on answering, and as the address the module sees.
        (HttpStatusCode old, _, Uri stayed) = await admin.Get($"{before}/who");
        Assert.Equal((HttpStatusCode.OK, $"{before}/who"), (old, stayed.ToString()));
        Assert.Equal(before, (await admin.Read<JsonElement>($"{before}/who")).GetProperty("appUrl").GetString());

        // Until another module is given it.
        await admin.Do($"{open}/subdomain", new SubdomainRequest { Subdomain = "fixture" });
        using Browser visitor = portal.Browser();
        Assert.Equal("visitor", (await visitor.Get($"{before}/")).Body);
        await portal.Restart();
        Assert.Equal("demo", (await portal.Services.GetRequiredService<IAppStore>().Find("fixture"))!.Subdomain);
    }

    [Fact]
    public async Task AModuleThatDoesNotStartKeepsThePortalFromStarting()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        IAppManager apps = portal.Services.GetRequiredService<IAppManager>();
        string page = $"{portal.Url}/_portal/admin/modules/fixture";
        string app = portal.AppUrl("fixture");

        // An exception of a request ends that request only.
        Assert.Equal(HttpStatusCode.InternalServerError, (await admin.Get($"{app}/throw")).Status);
        Assert.Contains("asked to throw", await apps.Log("fixture"));
        Assert.Equal("first", (await admin.Get($"{app}/")).Body);

        await admin.Do($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["behavior"] = "start" } });
        await portal.Restart();
        await portal.Stopped();

        apps = portal.Services.GetRequiredService<IAppManager>();
        Assert.StartsWith("Fixture did not start: ", apps.Failure);
        Assert.Contains("told not to start", apps.Failure);
        Assert.Contains("told not to start", await apps.Log("fixture"));

        await portal.Services.GetRequiredService<IAppStore>().SetSetting("fixture", "behavior", null);
        await portal.Restart();
        Assert.Null(portal.Services.GetRequiredService<IAppManager>().Failure);
        using Browser again = await portal.SignedIn("admin@example.test");
        Assert.Equal("Running", (await again.Read<ModuleDetail>(page)).Module.State);
    }

    private static async Task<string> Visit(Browser browser, string app)
    {
        using HttpRequestMessage visit = new(HttpMethod.Post, $"{app}/visit");
        visit.Headers.Add("Origin", app);
        (HttpStatusCode status, string count, _) = await browser.Send(visit);
        Assert.True(status == HttpStatusCode.OK, $"The visit was answered {status}: {count}");
        return count;
    }

    private static async Task<ClientWebSocket> Connect(Browser browser, string app, string? origin)
    {
        ClientWebSocket socket = new();
        if (origin is not null)
        {
            socket.Options.SetRequestHeader("Origin", origin);
        }

        HttpMessageInvoker invoker = new(browser.Handler, disposeHandler: false);
        await socket.ConnectAsync(new Uri($"{app.Replace("http://", "ws://")}/socket"), invoker, default);
        return socket;
    }
}
