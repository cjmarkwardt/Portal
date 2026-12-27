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
        Assert.Contains("blazor.webassembly.js", home);
        MeView me = await local.Read<MeView>($"{here}/api/me");
        Assert.Equal((false, true, true), (me.SignedIn, me.Local, me.IsAdmin));
        foreach (string page in (string[])["/admin/modules", "/admin/users", "/admin/roles", "/admin/mail", "/admin/system"])
        {
            Assert.Equal(HttpStatusCode.OK, (await local.Get($"{here}{page}")).Status);
            Assert.Equal(HttpStatusCode.OK, (await local.Call($"{here}/api{page}")).Status);
        }

        // Pages of an account are not here, nor is what they ask for.
        foreach (string page in (string[])["/login", "/account", "/authorize", "/password", "/api/session", "/api/invite"])
        {
            Assert.Equal("/", (await local.Get($"{here}{page}")).Address.AbsolutePath);
        }

        // Turning it off needs another way in first.
        Assert.Contains("First create an administrator", (await local.Post($"{here}/api/admin/system/local/off")).Message);

        Reply invited = await local.Do($"{here}/api/admin/users", new UserInviteRequest { Email = "admin@example.test", Roles = [1] });
        using Browser admin = portal.Browser();
        await admin.Do($"{portal.Url}/api/password", new NewPasswordRequest { Token = invited.Link!.Split("token=")[1], Password = portal.Password, Again = portal.Password });
        using Browser signedIn = await portal.SignedIn("admin@example.test");

        // An administrator account makes others.
        Assert.Contains("/password?token=", (await signedIn.Do($"{portal.Url}/api/admin/users", new UserInviteRequest { Email = "second@example.test", Roles = [1] })).Link);

        await local.Do($"{here}/api/admin/system/local/off");
        (HttpStatusCode off, string message, _) = await local.Get($"{here}/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, off);
        Assert.Contains("Local admin is off", message);
        Assert.Equal(HttpStatusCode.Forbidden, (await local.Call($"{here}/api/admin/system/local/on", new { })).Status);

        await signedIn.Do($"{portal.Url}/api/admin/system/local/on");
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
        Assert.Equal(HttpStatusCode.Unauthorized, (await outside.Call($"{portal.Url}/api/admin/users")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await outside.Get($"http://localhost:{portal.Config.Port}/admin/users")).Status);

        // A website whose name points at this computer, or something forwarding to the local port.
        Assert.Equal(HttpStatusCode.Forbidden, (await local.Get($"http://evil.test:{port}/api/admin/users")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await local.Get($"{portal.Config.Url("portal")}/api/admin/users".Replace($":{portal.Config.Port}", $":{port}"))).Status);
        foreach (string header in (string[])["X-Forwarded-For", "CF-Connecting-IP"])
        {
            using HttpRequestMessage forwarded = new(HttpMethod.Get, $"{here}/api/admin/users");
            forwarded.Headers.Add(header, "203.0.113.5");
            Assert.Equal(HttpStatusCode.Forbidden, (await local.Send(forwarded)).Status);
        }

        // A change asked for by another page, such as another program's on this computer.
        foreach (string? origin in (string?[])[null, "null", "http://evil.test", "http://localhost:1"])
        {
            using HttpRequestMessage forged = new(HttpMethod.Post, $"{here}/api/admin/roles") { Content = JsonContent.Create(new NameRequest { Name = "Sneaky" }) };
            forged.Headers.Add("X-Portal", "1");
            if (origin is not null)
            {
                forged.Headers.Add("Origin", origin);
            }

            Assert.Equal(HttpStatusCode.BadRequest, (await local.Send(forged)).Status);
        }

        Assert.DoesNotContain(await local.Read<List<RoleView>>($"{here}/api/admin/roles"), role => role.Name == "Sneaky");
        Assert.Contains("Role added", (await local.Do($"{here}/api/admin/roles", new NameRequest { Name = "Editors" })).Message);
    }
}
