namespace Markwardt.Portal.Tests.Integration;

public sealed class AppTests
{
    [Fact]
    public async Task AnAppIsInstalledUsedUpdatedAndRemoved()
    {
        await using TestPortal portal = await TestPortal.Start();
        await portal.Release("v1.0.0");
        using Browser admin = await portal.Admin();
        string page = $"{portal.Url}/admin/modules/sample";
        string app = portal.AppUrl("sample");
        await admin.Submit($"{portal.Url}/admin/mail", "/admin/mail", ("host", "127.0.0.1"), ("port", $"{portal.Smtp.Port}"), ("security", "none"), ("user", ""), ("password", ""), ("from", "portal@example.test"), ("fromName", "Portal"));

        (_, string installed, _) = await admin.Submit($"{portal.Url}/admin/modules", "/admin/modules", ("repository", "https://github.com/owner/sample"), ("subdomain", "sample"));
        Assert.True(installed.Contains("1.0.0 installed."), installed);
        string log = await portal.Services.GetRequiredService<IAppManager>().Log("sample");
        Assert.Contains("Started version 1.0.0.", log);
        Assert.DoesNotContain("XML encryptor", log);

        // The sign-in of the portal carries over to the app by itself.
        (HttpStatusCode home, string body, Uri address) = await admin.Get($"{app}/");
        Assert.Equal((HttpStatusCode.OK, $"{app}/"), (home, address.ToString()));
        Assert.Contains("Hello, admin@example.test", body);
        Assert.Contains("portal-header", body);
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
        await admin.Submit(page, "/admin/modules/sample/settings", ("setting.greeting", "Howdy"), ("setting.api-key", "secret value"));
        (_, string greeted, _) = await admin.Get($"{app}/");
        Assert.Contains("Howdy, admin@example.test", greeted);
        Assert.Contains("API key: set", greeted);
        (_, string directory, _) = await admin.Get($"{app}/users");
        Assert.Contains("admin@example.test", directory);
        Assert.DoesNotContain("password", directory, StringComparison.OrdinalIgnoreCase);
        (_, string about, _) = await admin.Get($"{app}/about");
        Assert.Contains("\"name\":\"Sample\"", about);
        await admin.Submit(page, "/admin/modules/sample/sender", ("name", "Sample app"), ("address", "sample@example.test"));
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
        await admin.Submit($"{portal.Url}/admin/roles/{role}", $"/admin/roles/{role}/grants", ("grant", "sample:access"));
        (HttpStatusCode opened, string plain, _) = await sam.Get($"{app}/");
        Assert.Equal(HttpStatusCode.OK, opened);
        Assert.DoesNotContain("Reports", plain);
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
        await sam.Submit($"{portal.Url}/logout", "/logout");
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<WebSocketException>(() => socket.ReceiveAsync(new ArraySegment<byte>(buffer), limit.Token));
        (_, _, Uri signedOut) = await sam.Get($"{app}/");
        Assert.Equal("/login", signedOut.AbsolutePath);

        // A new release waits for a restart, while the installed one goes on; data and settings stay.
        await portal.Release("v1.1.0");
        (_, string offered, _) = await admin.Submit($"{portal.Url}/admin/modules", "/admin/modules/check");
        Assert.Contains("Update to 1.1.0", offered);
        (_, string waiting, _) = await admin.Submit(page, "/admin/modules/sample/update");
        Assert.Contains("1 update waiting", waiting);
        Assert.Contains("version 1.0.0", waiting);
        (_, string dropped, _) = await admin.Submit(page, "/admin/modules/sample/cancel");
        Assert.DoesNotContain("waiting</h2>", dropped);
        Assert.Contains("Update to 1.1.0", dropped);
        await admin.Submit(page, "/admin/modules/sample/update");
        await portal.Restart(admin);
        (_, string updated, _) = await admin.Get(page);
        Assert.Contains("version 1.1.0", updated);
        Assert.DoesNotContain("waiting</h2>", updated);
        Assert.Equal("2", await Visit(admin, app));
        (_, string kept, _) = await admin.Get($"{app}/");
        Assert.Contains("Howdy, admin@example.test", kept);

        // Stopping, starting and moving.
        (_, string stopped, _) = await admin.Submit(page, "/admin/modules/sample/stop");
        Assert.Contains("Stopped", stopped);
        (HttpStatusCode unavailable, _, _) = await admin.Get($"{app}/");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable);
        await admin.Submit(page, "/admin/modules/sample/start");
        (_, string taken, _) = await admin.Submit(page, "/admin/modules/sample/subdomain", ("subdomain", "portal"));
        Assert.Contains("already in use", taken);
        await admin.Submit(page, "/admin/modules/sample/subdomain", ("subdomain", "demo"));
        (HttpStatusCode moved, _, _) = await admin.Get($"{portal.AppUrl("demo")}/");
        Assert.Equal(HttpStatusCode.OK, moved);
        (HttpStatusCode old, _, _) = await admin.Get($"{app}/");
        Assert.Equal(HttpStatusCode.NotFound, old);

        // Deleting keeps the data unless it is to go.
        string data = Path.Combine(portal.Config.DataFolder, "apps", "sample", "data", "sample.db");
        await admin.Submit(page, "/admin/modules/sample/delete");
        Assert.True(File.Exists(data));
        await portal.Release("v1.3.0");
        await admin.Submit($"{portal.Url}/admin/modules", "/admin/modules", ("repository", "owner/sample"), ("subdomain", "sample"));
        await admin.Get($"{app}/");
        Assert.Equal("3", await Visit(admin, app));
        await admin.Submit(page, "/admin/modules/sample/delete", ("purge", "on"));
        Assert.False(File.Exists(data));
    }

    private async Task<string> Visit(Browser browser, string app)
    {
        using HttpRequestMessage visit = new(HttpMethod.Post, $"{app}/visit");
        visit.Headers.Add("Origin", app);
        (HttpStatusCode status, string count, _) = await browser.Send(visit);
        Assert.True(status == HttpStatusCode.OK, $"The visit was answered {status}: {count}");
        return count;
    }
}
