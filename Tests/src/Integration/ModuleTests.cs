namespace Markwardt.Portal.Tests.Integration;

public sealed class ModuleTests
{
    [Fact]
    public async Task AModuleIsUsedAndSetUpByThoseWhoMayDoSo()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string modules = $"{portal.Url}/api/admin/modules";
        string page = $"{modules}/fixture";
        string app = portal.AppUrl("fixture");

        ModulesView view = await admin.Read<ModulesView>(modules);
        Assert.Equal([("Fixture", "Running"), ("Open", "Running")], view.Modules.Select(module => (module.Name, module.State)));
        Assert.Contains("Started with portal", await portal.Services.GetRequiredService<IAppManager>().Log("fixture"));

        // The sign-in of the portal carries over to the module by itself.
        (HttpStatusCode home, string body, Uri address) = await admin.Get($"{app}/");
        Assert.Equal((HttpStatusCode.OK, "first", $"{app}/"), (home, body, address.ToString()));
        JsonElement seen = await admin.Read<JsonElement>($"{app}/who");
        Assert.Equal("admin@example.test", seen.GetProperty("email").GetString());
        Assert.Equal(portal.Url, seen.GetProperty("portalUrl").GetString());
        Assert.Equal(app, seen.GetProperty("appUrl").GetString());
        Assert.Equal(["Fixture", "Open"], seen.GetProperty("apps").EnumerateArray().Select(name => name.GetString()));

        using Browser visitor = portal.Browser();
        Assert.Equal("anonymous", (await visitor.Get($"{app}/open")).Body);
        Assert.Equal("/login", (await visitor.Get($"{app}/reports")).Address.AbsolutePath);
        using HttpResponseMessage api = await visitor.Http.GetAsync($"{app}/who");
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);

        // What a visitor claims never reaches the module, and the portal's cookies stay with the portal.
        using HttpRequestMessage claims = new(HttpMethod.Get, $"{app}/request");
        claims.Headers.Add("X-Forwarded-For", "198.51.100.1");
        claims.Headers.Add("CF-Connecting-IP", "203.0.113.9");
        claims.Headers.Add("Cookie", "theme=dark");
        JsonElement request = JsonDocument.Parse((await admin.Send(claims)).Body).RootElement;
        Assert.Equal(string.Empty, request.GetProperty("forwarded").GetString());
        Assert.Equal("203.0.113.9", request.GetProperty("client").GetString());
        Assert.DoesNotContain("portal_", request.GetProperty("cookie").GetString());
        Assert.Contains("theme=dark", request.GetProperty("cookie").GetString());
        using HttpResponseMessage cookies = await admin.Http.GetAsync($"{app}/cookie");
        string set = Assert.Single(cookies.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("theme=dark", set);
        Assert.DoesNotContain("domain", set, StringComparison.OrdinalIgnoreCase);

        using HttpRequestMessage foreign = new(HttpMethod.Post, $"{app}/visit");
        foreign.Headers.Add("Origin", "http://evil.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Send(foreign)).Status);
        Assert.Equal("1", await Visit(admin, app));

        // Settings restart the module, and a secret is never shown again. Its data stays.
        await admin.Do($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["word"] = "second", ["api-key"] = "secret value" } });
        Assert.Equal("second", (await admin.Get($"{app}/")).Body);
        Assert.Equal("2", await Visit(admin, app));
        SettingView key = (await admin.Read<ModuleDetail>(page)).Settings.Single(setting => setting.Id == "api-key");
        Assert.Equal((string.Empty, true, true), (key.Value, key.IsSet, key.IsSecret));
        Assert.DoesNotContain("secret value", (await admin.Call(page)).Body);

        // Roles decide who gets in and what they may do there.
        string id = await portal.Account("sam@example.test");
        string roles = $"{portal.Url}/api/admin/users/{id}/roles";
        using Browser sam = await portal.SignedIn("sam@example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.Get($"{app}/")).Status);
        await admin.Do(roles, new RolesRequest { Roles = [new HeldRoleView { Module = "fixture", Id = "reader" }] });
        Assert.Equal(HttpStatusCode.OK, (await sam.Get($"{app}/")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.Get($"{app}/reports")).Status);
        await admin.Do(roles, new RolesRequest { Roles = [new HeldRoleView { Module = "fixture", Id = "reporter" }] });
        Assert.Equal(HttpStatusCode.OK, (await sam.Get($"{app}/reports")).Status);
        Assert.Contains("no such role", (await admin.Post(roles, new RolesRequest { Roles = [new HeldRoleView { Module = "fixture", Id = "access" }] })).Message);

        // An open WebSocket ends with the sign-in that opened it.
        using ClientWebSocket socket = new();
        using HttpMessageInvoker invoker = new(sam.Handler, disposeHandler: false);
        await socket.ConnectAsync(new Uri($"{app.Replace("http://", "ws://")}/socket"), invoker, default);
        await socket.SendAsync("ping"u8.ToArray(), WebSocketMessageType.Text, true, default);
        byte[] buffer = new byte[16];
        WebSocketReceiveResult echoed = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), default);
        Assert.Equal("ping", Encoding.UTF8.GetString(buffer, 0, echoed.Count));
        await sam.Delete($"{portal.Url}/api/session");
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<WebSocketException>(() => socket.ReceiveAsync(new ArraySegment<byte>(buffer), limit.Token));
        Assert.Equal("/login", (await sam.Get($"{app}/")).Address.AbsolutePath);
    }

    [Fact]
    public async Task ADisabledModuleIsClosedUntilItIsEnabledAgain()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string page = $"{portal.Url}/api/admin/modules/fixture";
        string app = portal.AppUrl("fixture");
        await admin.Get($"{app}/");
        Assert.Equal("1", await Visit(admin, app));

        await admin.Do($"{page}/disable");

        Assert.Equal(("Disabled", false), ((await admin.Read<ModuleDetail>(page)).Module.State, (await admin.Read<ModuleDetail>(page)).IsEnabled));
        (HttpStatusCode closed, string body, _) = await admin.Get($"{app}/");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, closed);
        Assert.Contains("is disabled", body);
        Assert.Equal(["Open"], (await admin.Read<MeView>($"{portal.Url}/api/me")).Modules.Select(module => module.Name));
        await portal.Restart();
        Assert.Equal(AppState.Stopped, portal.Services.GetRequiredService<IAppManager>().State("fixture"));

        await admin.Do($"{page}/enable");
        Assert.Equal("2", await Visit(admin, app));
    }

    [Fact]
    public async Task AModuleIsMovedToAnySubdomainThatReachesThePortal()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string page = $"{portal.Url}/api/admin/modules/fixture";
        string open = $"{portal.Url}/api/admin/modules/open";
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

        // The old name goes on answering, with its own sign-in and as the address the module sees.
        using Browser again = await portal.SignedIn("admin@example.test");
        (HttpStatusCode old, _, Uri stayed) = await again.Get($"{before}/who");
        Assert.Equal((HttpStatusCode.OK, $"{before}/who"), (old, stayed.ToString()));
        Assert.Equal(before, (await again.Read<JsonElement>($"{before}/who")).GetProperty("appUrl").GetString());

        // Until another module is given it.
        await admin.Do($"{open}/subdomain", new SubdomainRequest { Subdomain = "fixture" });
        using Browser visitor = portal.Browser();
        Assert.Equal("visitor", (await visitor.Get($"{before}/")).Body);
        await portal.Restart();
        Assert.Equal("demo", (await portal.Services.GetRequiredService<IAppStore>().Find("fixture"))!.Subdomain);
    }

    [Fact]
    public async Task AModuleThatDoesNotStartStaysOffAndTheOthersGoOn()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        IAppManager apps = portal.Services.GetRequiredService<IAppManager>();
        string page = $"{portal.Url}/api/admin/modules/fixture";
        string app = portal.AppUrl("fixture");
        using Browser visitor = portal.Browser();

        // An exception of a request ends that request only.
        Assert.Equal(HttpStatusCode.InternalServerError, (await admin.Get($"{app}/throw")).Status);
        Assert.Contains("asked to throw", await apps.Log("fixture"));
        Assert.Equal("first", (await admin.Get($"{app}/")).Body);

        Reply load = await admin.Post($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["behavior"] = "load" } });
        Assert.Contains("told not to load", load.Message);
        Reply start = await admin.Post($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["behavior"] = "start" } });
        Assert.Contains("The settings were saved, but the module did not start.", start.Message);
        Assert.Contains("told not to start", start.Message);

        await portal.Restart();

        ModuleDetail failed = await admin.Read<ModuleDetail>(page);
        Assert.Equal(("Failed", true), (failed.Module.State, failed.IsEnabled));
        Assert.Contains("told not to start", failed.Module.Error);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await admin.Get($"{app}/")).Status);
        Assert.Equal("visitor", (await visitor.Get($"{portal.AppUrl("open")}/")).Body);

        await admin.Do($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["behavior"] = "fine" } });
        ModuleDetail recovered = await admin.Read<ModuleDetail>(page);
        Assert.Equal(("Running", null), (recovered.Module.State, recovered.Module.Error));
    }

    [Fact]
    public async Task ModulesThatTookThePortalDownAreDisabled()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        string version = PortalInstallation.Current().Version;

        // As if the portal had ended while the module was starting.
        await portal.Services.GetRequiredService<ICrashLog>().Starting("fixture", version);
        await portal.Restart();
        AppRecord off = (await portal.Services.GetRequiredService<IAppStore>().Find("fixture"))!;
        Assert.False(off.IsEnabled);
        Assert.Contains("took the portal down while starting", off.Error);
        Assert.Equal(AppState.Running, portal.Services.GetRequiredService<IAppManager>().State("open"));

        // Enabling it gives it another chance, and what another version of the portal left behind does not count.
        await portal.Services.GetRequiredService<IAppManager>().Start("fixture");
        await portal.Services.GetRequiredService<ICrashLog>().Starting("fixture", "0.0.1");
        await portal.Restart();
        Assert.Equal(AppState.Running, portal.Services.GetRequiredService<IAppManager>().State("fixture"));

        for (int crash = 0; crash < 3; crash++)
        {
            portal.Services.GetRequiredService<ICrashLog>().Crashed("fixture");
        }

        await portal.Restart();
        AppRecord repeated = (await portal.Services.GetRequiredService<IAppStore>().Find("fixture"))!;
        Assert.False(repeated.IsEnabled);
        Assert.Contains("again and again", repeated.Error);
    }

    [Fact]
    public async Task TheCheckOfAnEarlierPortalTestLoadsTheBuiltInModules()
    {
        using TempFolder folder = new();
        string request = folder.File("check.json");

        // As version 0.1.58 writes it: its installed modules with their files.
        await File.WriteAllTextAsync(request, """[{"id":"dev","file":"/nowhere/app.dll","settings":{}},{"id":"sample","file":"/nowhere/sample.dll","settings":{"greeting":"Hi"}}]""");
        StringWriter output = new();

        int code = await new Cli(TextReader.Null, output, false).Run(["check", request]);

        Assert.True(code == 0, output.ToString());
        Assert.Equal($"{ModuleCheck.Marker}[]", output.ToString().Trim().Split('\n')[^1].Trim());
    }

    [Fact]
    public async Task ACheckTellsWhichModuleDoesNotLoad()
    {
        ModuleChecker checker = new(Published.Fixtures(), new ModuleFiles(PortalInstallation.Current()), new ModuleLoader());

        IReadOnlyList<ModuleProblem> problems = await checker.Check(
            [
                new ModuleToCheck { Id = "fixture", Settings = new Dictionary<string, string> { ["behavior"] = "load" } },
                new ModuleToCheck { Id = "open", Settings = new Dictionary<string, string>() },
                new ModuleToCheck { Id = "unknown", Settings = new Dictionary<string, string>() },
            ]);

        ModuleProblem problem = Assert.Single(problems);
        Assert.Equal(("fixture", "The fixture was told not to load."), (problem.Id, problem.Error));
    }

    [Fact]
    public async Task AModuleRunsByItselfWithAStandInUser()
    {
        using TempFolder folder = new();
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development, ContentRootPath = folder.Path });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using WebApplication app = PortalModule.Build(new Standalone(), builder);
        await app.StartAsync();
        using HttpClient client = new() { BaseAddress = new Uri(app.Urls.First()) };

        Assert.Equal("developer@localhost 1", await client.GetStringAsync("/"));
        Assert.True(Directory.Exists(Path.Combine(folder.Path, ".portal-data")));
    }

    private static async Task<string> Visit(Browser browser, string app)
    {
        using HttpRequestMessage visit = new(HttpMethod.Post, $"{app}/visit");
        visit.Headers.Add("Origin", app);
        (HttpStatusCode status, string count, _) = await browser.Send(visit);
        Assert.True(status == HttpStatusCode.OK, $"The visit was answered {status}: {count}");
        return count;
    }

    private sealed class Standalone : IPortalModule
    {
        public void Use(WebApplication app)
            => app.MapGet("/", async (PortalUser user, IPortal portal) => $"{user.Email} {(await portal.Users.List()).Count}").RequirePermission("anything");
    }
}
