namespace Markwardt.Portal.Tests.Integration;

public sealed class LocalAdminTests
{
    [Fact]
    public async Task TheAdminCommandMakesAnAdministratorAndSetsItsPasswordAgain()
    {
        using TempFolder folder = new();
        string config = folder.File("config.json");
        await File.WriteAllTextAsync(config, JsonSerializer.Serialize(new { domain = "example.test", dataFolder = folder.File("data") }));
        StringWriter output = new();

        foreach (string password in (string[])["the first password", "the second password"])
        {
            int code = await new Cli(new StringReader(password), output, false).Run(["admin", "admin@example.test", "--config", config]);

            Assert.True(code == 0, output.ToString());
        }

        Assert.Contains("admin@example.test is an administrator", output.ToString());
    }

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
        foreach (string page in (string[])["/admin/modules", "/admin/users", "/admin/settings"])
        {
            Assert.Equal(HttpStatusCode.OK, (await local.Get($"{here}{page}")).Status);
        }

        foreach (string read in (string[])["modules", "users", "signup", "mail", "system"])
        {
            Assert.Equal(HttpStatusCode.OK, (await local.Call($"{here}/api/admin/{read}")).Status);
        }

        // Pages of an account are not here, nor is what they ask for.
        foreach (string page in (string[])["/login", "/account", "/authorize", "/password", "/signup", "/confirm", "/api/session", "/api/signup", "/api/invite"])
        {
            Assert.Equal("/", (await local.Get($"{here}{page}")).Address.AbsolutePath);
        }

        // Turning it off needs another way in first.
        Assert.Contains("First make an administrator", (await local.Post($"{here}/api/admin/system/local/off")).Message);

        // The first administrator signs up like anyone, and is confirmed and given the role from the computer.
        using Browser admin = portal.Browser();
        Assert.Contains("administrator has to confirm", (await admin.Do($"{portal.Url}/api/signup", new SignUpRequest { Name = "Ada", Email = "admin@example.test", Password = portal.Password })).Message);
        string id = (await local.Read<UsersView>($"{here}/api/admin/users")).Users.Single().Id;
        await local.Do($"{here}/api/admin/users/{id}/confirm");
        await local.Do($"{here}/api/admin/users/{id}/roles", new RolesRequest { Roles = [new HeldRoleView { Module = string.Empty, Id = "admin" }] });
        using Browser signedIn = await portal.SignedIn("admin@example.test");

        // An administrator account makes others.
        string second = await portal.Account("second@example.test");
        await signedIn.Do($"{portal.Url}/api/admin/users/{second}/roles", new RolesRequest { Roles = [new HeldRoleView { Module = string.Empty, Id = "admin" }] });

        await local.Do($"{here}/api/admin/system/local/off");
        (HttpStatusCode off, string message, _) = await local.Get($"{here}/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, off);
        Assert.Contains("Local Admin Is Off", message);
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
            using HttpRequestMessage forged = new(HttpMethod.Post, $"{here}/api/admin/signup") { Content = JsonContent.Create(new SignUpView { ConfirmsEmail = false, MailLimit = 0, AddressLimit = 0 }) };
            forged.Headers.Add("X-Portal", "1");
            if (origin is not null)
            {
                forged.Headers.Add("Origin", origin);
            }

            Assert.Equal(HttpStatusCode.BadRequest, (await local.Send(forged)).Status);
        }

        Assert.True((await local.Read<SignUpView>($"{here}/api/admin/signup")).ConfirmsEmail);
        await local.Do($"{here}/api/admin/signup", new SignUpView { ConfirmsEmail = false, MailLimit = 0, AddressLimit = 0 });
        Assert.False((await local.Read<SignUpView>($"{here}/api/admin/signup")).ConfirmsEmail);
    }
}
