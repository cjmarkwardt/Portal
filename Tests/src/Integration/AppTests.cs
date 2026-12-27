namespace Markwardt.Portal.Tests.Integration;

public sealed class AppTests
{
    [Fact]
    public async Task AnAppIsInstalledUsedUpdatedAndRemoved()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Release("v1.0.0");
        using Browser admin = await portal.Admin();
        string modules = $"{portal.Url}/api/admin/modules";
        string page = $"{modules}/sample";
        string app = portal.AppUrl("sample");
        await portal.SetUpMail();

        Reply installed = await admin.Do(modules, new AddModuleRequest { Source = "https://github.com/owner/sample", Subdomain = "sample" });
        Assert.Contains("1.0.0 installed.", installed.Message);
        Assert.Equal("/admin/modules/sample", installed.Url);
        string log = await portal.Services.GetRequiredService<IAppManager>().Log("sample");
        Assert.Contains("Started version 1.0.0.", log);
        Assert.DoesNotContain("XML encryptor", log);

        // The sign-in of the portal carries over to the app by itself.
        (HttpStatusCode home, string body, Uri address) = await admin.Get($"{app}/");
        Assert.Equal((HttpStatusCode.OK, $"{app}/"), (home, address.ToString()));
        Assert.Contains("blazor.webassembly.js", body);
        JsonElement seeing = await Home(admin, app);
        Assert.Equal("admin@example.test", seeing.GetProperty("email").GetString());
        Assert.Equal(portal.Url, seeing.GetProperty("portalUrl").GetString());
        (_, string component, _) = await admin.Get($"{app}/component");
        Assert.Contains("portal-header", component);

        // Static files come out of the module.
        using Browser visitor = portal.Browser();
        (HttpStatusCode styled, string css, _) = await visitor.Get($"{app}/sample.css");
        Assert.Equal(HttpStatusCode.OK, styled);
        Assert.Contains("font:", css);

        (_, string open, _) = await visitor.Get($"{app}/open");
        Assert.Contains("Visitor: anonymous", open);
        (_, _, Uri login) = await visitor.Get($"{app}/reports");
        Assert.Equal("/login", login.AbsolutePath);
        using HttpResponseMessage api = await visitor.Http.GetAsync($"{app}/about");
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);

        // What a visitor claims never reaches the app, and the portal's cookies stay with the portal.
        using HttpRequestMessage claims = new(HttpMethod.Get, $"{app}/request");
        claims.Headers.Add("X-Forwarded-For", "198.51.100.1");
        claims.Headers.Add("CF-Connecting-IP", "203.0.113.9");
        claims.Headers.Add("Cookie", "theme=dark");
        (_, string seen, _) = await admin.Send(claims);
        JsonElement request = JsonDocument.Parse(seen).RootElement;
        Assert.Equal("", request.GetProperty("forwarded").GetString());
        Assert.Equal("203.0.113.9", request.GetProperty("client").GetString());
        Assert.DoesNotContain("portal_", request.GetProperty("cookie").GetString());
        Assert.Contains("theme=dark", request.GetProperty("cookie").GetString());
        using HttpResponseMessage cookies = await admin.Http.GetAsync($"{app}/cookie");
        string set = Assert.Single(cookies.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("theme=dark", set);
        Assert.DoesNotContain("domain", set, StringComparison.OrdinalIgnoreCase);

        using HttpRequestMessage foreign = new(HttpMethod.Post, $"{app}/visit");
        foreign.Headers.Add("Origin", "http://evil.test");
        (HttpStatusCode crossSite, _, _) = await admin.Send(foreign);
        Assert.Equal(HttpStatusCode.Forbidden, crossSite);

        // The database is a package with a native library, both of which come out of the module.
        Assert.Equal("1", await Visit(admin, app));

        // Settings, the user list and mail.
        await admin.Do($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["greeting"] = "Howdy", ["api-key"] = "secret value" } });
        JsonElement greeted = await Home(admin, app);
        Assert.Equal(("Howdy", true), (greeted.GetProperty("greeting").GetString(), greeted.GetProperty("hasKey").GetBoolean()));
        ModuleDetail detail = await admin.Read<ModuleDetail>(page);
        SettingView key = detail.Settings.Single(setting => setting.Id == "api-key");
        Assert.Equal((string.Empty, true, true), (key.Value, key.IsSet, key.IsSecret));
        (_, string directory, _) = await admin.Get($"{app}/users");
        Assert.Contains("admin@example.test", directory);
        Assert.DoesNotContain("password", directory, StringComparison.OrdinalIgnoreCase);
        (_, string about, _) = await admin.Get($"{app}/about");
        Assert.Contains("\"name\":\"Sample\"", about);
        await admin.Do($"{page}/sender", new SenderRequest { Name = "Sample app", Address = "sample@example.test" });
        using HttpRequestMessage mail = new(HttpMethod.Post, $"{app}/mail");
        mail.Headers.Add("Origin", app);
        (_, string queued, _) = await admin.Send(mail);
        Assert.Contains("Queued", queued);
        Stopwatch waited = Stopwatch.StartNew();
        while (portal.Smtp.Messages.Count == 0 && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(100);
        }

        Assert.Contains("sample@example.test", Assert.Single(portal.Smtp.Messages));

        // Roles decide who gets in and what they may do there.
        IAccountService accounts = portal.Services.GetRequiredService<IAccountService>();
        await accounts.AddRole("Readers");
        long role = (await portal.Services.GetRequiredService<IRoleStore>().List()).Single(found => found.Name == "Readers").Id;
        string link = await accounts.Invite("sam@example.test", [role]);

        await accounts.UseLink(link.Split("token=")[1], portal.Password);
        using Browser sam = await portal.SignedIn("sam@example.test");
        (HttpStatusCode closed, _, _) = await sam.Get($"{app}/");
        Assert.Equal(HttpStatusCode.Forbidden, closed);
        await admin.Do($"{portal.Url}/api/admin/roles/{role}/grants", new GrantsRequest { Grants = [new GrantView { Module = "sample", Permission = "access" }] });
        (HttpStatusCode opened, _, _) = await sam.Get($"{app}/");
        Assert.Equal(HttpStatusCode.OK, opened);
        Assert.False((await Home(sam, app)).GetProperty("canReport").GetBoolean());
        (HttpStatusCode denied, _, _) = await sam.Get($"{app}/reports");
        Assert.Equal(HttpStatusCode.Forbidden, denied);
        await accounts.SetGrants(role, [new Grant("sample", "access"), new Grant("sample", "reports")]);
        (HttpStatusCode allowed, _, _) = await sam.Get($"{app}/reports");
        Assert.Equal(HttpStatusCode.OK, allowed);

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
        (_, _, Uri signedOut) = await sam.Get($"{app}/");
        Assert.Equal("/login", signedOut.AbsolutePath);

        // A new release waits for a restart, while the installed one goes on; data and settings stay.
        await portal.Release("v1.1.0");
        await admin.Do($"{modules}/check");
        Assert.Equal("1.1.0", (await admin.Read<ModulesView>(modules)).Modules.Single().Update);
        await admin.Do($"{page}/update");
        ModuleDetail waiting = await admin.Read<ModuleDetail>(page);
        Assert.Equal(("1.0.0", "1.1.0", 1), (waiting.Module.Version, waiting.Module.Pending, waiting.Waiting.Count));
        await admin.Do($"{page}/cancel");
        ModuleDetail dropped = await admin.Read<ModuleDetail>(page);
        Assert.Equal((null, "1.1.0", 0), (dropped.Module.Pending, dropped.Module.Update, dropped.Waiting.Count));
        await admin.Do($"{page}/update");
        await portal.Restart(admin);
        ModuleDetail updated = await admin.Read<ModuleDetail>(page);
        Assert.Equal(("1.1.0", null, 0), (updated.Module.Version, updated.Module.Pending, updated.Waiting.Count));
        Assert.Equal("2", await Visit(admin, app));
        Assert.Equal("Howdy", (await Home(admin, app)).GetProperty("greeting").GetString());

        // Stopping, starting and moving.
        await admin.Do($"{page}/stop");
        Assert.Equal("Stopped", (await admin.Read<ModuleDetail>(page)).Module.State);
        (HttpStatusCode unavailable, _, _) = await admin.Get($"{app}/");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable);
        await admin.Do($"{page}/start");
        Assert.Contains("already in use", (await admin.Post($"{page}/subdomain", new SubdomainRequest { Subdomain = "portal" })).Message);
        await admin.Do($"{page}/subdomain", new SubdomainRequest { Subdomain = "demo" });
        (HttpStatusCode moved, _, _) = await admin.Get($"{portal.AppUrl("demo")}/");
        Assert.Equal(HttpStatusCode.OK, moved);
        (HttpStatusCode old, _, _) = await admin.Get($"{app}/");
        Assert.Equal(HttpStatusCode.NotFound, old);

        // Deleting keeps the data unless it is to go.
        string data = Path.Combine(portal.Config.DataFolder, "apps", "sample", "data", "sample.db");
        await admin.Do($"{page}/delete", new UninstallRequest());
        Assert.True(File.Exists(data));
        await portal.Release("v1.3.0");
        await admin.Do(modules, new AddModuleRequest { Source = "owner/sample", Subdomain = "sample" });
        await admin.Get($"{app}/");
        Assert.Equal("3", await Visit(admin, app));
        await admin.Do($"{page}/delete", new UninstallRequest { Purge = true });
        Assert.False(File.Exists(data));
    }

    private async Task<JsonElement> Home(Browser browser, string app)
        => await browser.Read<JsonElement>($"{app}/api/home");

    private async Task<string> Visit(Browser browser, string app)
    {
        using HttpRequestMessage visit = new(HttpMethod.Post, $"{app}/visit");
        visit.Headers.Add("Origin", app);
        (HttpStatusCode status, string count, _) = await browser.Send(visit);
        Assert.True(status == HttpStatusCode.OK, $"The visit was answered {status}: {count}");
        return count;
    }
}
