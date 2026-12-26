namespace Markwardt.Portal.Tests.Integration;

public sealed class LocalAdminTests
{
    [Fact]
    public async Task ANewPortalIsSetUpFromTheComputerItself()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser local = portal.Local();
        string here = portal.Config.LocalUrl;

        (HttpStatusCode status, string home, _) = await local.Get($"{here}/");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Local admin", home);
        Assert.DoesNotContain("Sign out", home);
        foreach (string page in (string[])["/admin/modules", "/admin/users", "/admin/roles", "/admin/mail", "/admin/system"])
        {
            Assert.Equal(HttpStatusCode.OK, (await local.Get($"{here}{page}")).Status);
        }

        // The menu marks where one is, and a phone's table rows say what each value is.
        (_, string current, _) = await local.Get($"{here}/admin/users");
        Assert.Contains("href=\"/admin/users\" aria-current=\"page\"", current);
        Assert.DoesNotContain("href=\"/admin/modules\" aria-current", current);

        // Pages of an account are not here.
        foreach (string page in (string[])["/login", "/account", "/authorize", "/password"])
        {
            Assert.Equal("/", (await local.Get($"{here}{page}")).Address.AbsolutePath);
        }

        // Turning it off needs another way in first.
        (_, string refused, _) = await local.Submit($"{here}/admin/system", "/admin/system/local/off");
        Assert.Contains("First create an administrator", refused);

        (_, string invited, _) = await local.Submit($"{here}/admin/users", "/admin/users", ("email", "admin@example.test"), ("role", "1"));
        string link = WebUtility.HtmlDecode(Regex.Match(invited, "<code class=\"link\">([^<]+)</code>").Groups[1].Value);
        using Browser admin = portal.Browser();
        await admin.Submit(link, "/password", ("password", portal.Password), ("again", portal.Password));
        using Browser signedIn = await portal.SignedIn("admin@example.test");

        // An administrator account makes others.
        (_, string another, _) = await signedIn.Submit($"{portal.Url}/admin/users", "/admin/users", ("email", "second@example.test"), ("role", "1"));
        Assert.Contains("/password?token=", another);

        await local.Submit($"{here}/admin/system", "/admin/system/local/off");
        (HttpStatusCode off, string message, _) = await local.Get($"{here}/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, off);
        Assert.Contains("Local admin is off", message);
        using HttpRequestMessage post = new(HttpMethod.Post, $"{here}/admin/system/local/on") { Content = new FormUrlEncodedContent([]) };
        post.Headers.Add("Origin", here);
        Assert.Equal(HttpStatusCode.Forbidden, (await local.Send(post)).Status);

        await signedIn.Submit($"{portal.Url}/admin/system", "/admin/system/local/on");
        Assert.Equal(HttpStatusCode.OK, (await local.Get($"{here}/admin/users")).Status);
    }

    [Fact]
    public async Task OnlyABrowserOnTheComputerIsALocalAdministrator()
    {
        await using TestPortal portal = await TestPortal.Start();
        using Browser local = portal.Local();
        using Browser outside = portal.Browser();
        string here = portal.Config.LocalUrl;
        int port = portal.Config.LocalPort;

        // The public port always asks who is there, whatever name it is called by.
        Assert.Equal("/login", (await outside.Get($"{portal.Url}/admin/users")).Address.AbsolutePath);
        Assert.Equal(HttpStatusCode.NotFound, (await outside.Get($"http://localhost:{portal.Config.Port}/admin/users")).Status);

        // A website whose name points at this computer, or something forwarding to the local port.
        Assert.Equal(HttpStatusCode.Forbidden, (await local.Get($"http://evil.test:{port}/admin/users")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await local.Get($"{portal.Config.Url("portal")}/admin/users".Replace($":{portal.Config.Port}", $":{port}"))).Status);
        foreach (string header in (string[])["X-Forwarded-For", "CF-Connecting-IP"])
        {
            using HttpRequestMessage forwarded = new(HttpMethod.Get, $"{here}/admin/users");
            forwarded.Headers.Add(header, "203.0.113.5");
            Assert.Equal(HttpStatusCode.Forbidden, (await local.Send(forwarded)).Status);
        }

        // A form sent by another page, such as another program's on this computer.
        foreach (string? origin in (string?[])[null, "null", "http://evil.test", "http://localhost:1"])
        {
            using HttpRequestMessage forged = new(HttpMethod.Post, $"{here}/admin/roles") { Content = new FormUrlEncodedContent([KeyValuePair.Create("name", "Sneaky")]) };
            if (origin is not null)
            {
                forged.Headers.Add("Origin", origin);
            }

            Assert.Equal(HttpStatusCode.BadRequest, (await local.Send(forged)).Status);
        }

        Assert.DoesNotContain("Sneaky", (await local.Get($"{here}/admin/roles")).Body);
        (_, string added, _) = await local.Submit($"{here}/admin/roles", "/admin/roles", ("name", "Editors"));
        Assert.Contains("Role added", added);
    }
}
