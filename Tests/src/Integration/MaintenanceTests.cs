namespace Markwardt.Portal.Tests.Integration;

public sealed class MaintenanceTests
{
    [Fact]
    public async Task OnlyAdminsUseThePortalAndNoModuleIsOpenUntilItIsTurnedOffThroughRestarts()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        await portal.Account("sam@example.test", "Sam");
        using Browser sam = await portal.SignedIn("sam@example.test");
        string fixture = portal.AppUrl("fixture");
        string open = portal.AppUrl("open");
        Assert.Equal(HttpStatusCode.OK, (await admin.Get($"{fixture}/")).Status);
        Assert.Equal(HttpStatusCode.OK, (await admin.Get($"{open}/")).Status);
        using Process worker = Process.GetProcessById(await Worker(admin, open));

        Assert.True((await sam.Post($"{portal.Url}/api/admin/maintenance", new MaintenanceRequest { On = true })).IsError);
        Assert.False((await portal.Maintain(admin, true, "Back at noon.")).IsError);

        // The module was told while it ran, and then started anew, idle; its worker is gone.
        Assert.Equal("pausing\n", await File.ReadAllTextAsync(Path.Combine(portal.FixtureData, "entered")));
        Assert.Equal("working\nidle\n", await File.ReadAllTextAsync(Path.Combine(portal.FixtureData, "starts")));
        await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));

        async Task Closed(Browser signedIn, Browser other)
        {
            using Browser visitor = portal.Browser();
            foreach (string page in (string[])["/", "/signup", "/account", "/confirm?token=x", "/privacy"])
            {
                (HttpStatusCode status, string body, _) = await visitor.Get($"{portal.Url}{page}");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
                Assert.Contains("Back at noon.", body);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, (await other.Get($"{portal.Url}{page}")).Status);
            }

            Assert.Equal(HttpStatusCode.OK, (await visitor.Get($"{portal.Url}/login")).Status);

            // The frame of that page asks who is looking.
            Assert.Equal(HttpStatusCode.OK, (await visitor.Call($"{portal.Url}/_portal/me")).Status);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await visitor.Call($"{portal.Url}/api/signup", new SignUpRequest { Name = "New", Email = "new@example.test", Password = portal.Password })).Status);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await other.Call($"{portal.Url}/api/account/name", new NameRequest { Name = "Other" })).Status);
            Reply refused = await visitor.Post($"{portal.Url}/api/session", new SignInRequest { Email = "sam@example.test", Password = portal.Password });
            Assert.Equal((true, "Back at noon."), (refused.IsError, refused.Message));

            // Closed to admins too, requests and APIs alike.
            foreach (string address in (string[])[$"{fixture}/", $"{fixture}/open", $"{fixture}/_portal/me", $"{open}/worker", $"{open}/_portal/signin?return=%2F"])
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, (await signedIn.Get(address)).Status);
            }

            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await signedIn.Call($"{fixture}/visit", new { })).Status);
            Assert.True((await signedIn.Read<MeView>($"{portal.Url}/api/me")).InMaintenance);
            Assert.Empty((await signedIn.Read<MeView>($"{portal.Url}/api/me")).Modules);
        }

        await Closed(admin, sam);
        await portal.Restart();
        using Browser again = await portal.SignedIn("admin@example.test");
        using Browser still = portal.Browser();
        await Closed(again, still);
        Assert.Equal("working\nidle\nidle\n", await File.ReadAllTextAsync(Path.Combine(portal.FixtureData, "starts")));
        Assert.Equal("Back at noon.", (await again.Read<SystemView>($"{portal.Url}/api/admin/system")).MaintenanceMessage);

        Assert.False((await portal.Maintain(again, false)).IsError);
        Assert.EndsWith("idle\nworking\n", await File.ReadAllTextAsync(Path.Combine(portal.FixtureData, "starts")));
        Assert.Equal(HttpStatusCode.OK, (await again.Get($"{fixture}/")).Status);
        Assert.NotEqual(worker.Id, await Worker(again, open));
        using Browser back = await portal.SignedIn("sam@example.test");
        Assert.Equal(HttpStatusCode.OK, (await back.Get($"{portal.Url}/account")).Status);
    }

    [Fact]
    public async Task WhatHappensToAccountsMeanwhileReachesModulesAfterwards()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string sam = await portal.Account("sam@example.test", "Sam");
        await portal.Maintain(admin, true);

        await portal.Services.GetRequiredService<IAccountService>().Delete(sam);
        Assert.False(File.Exists(Path.Combine(portal.FixtureData, "deleted")));

        await portal.Maintain(admin, false);
        Assert.Equal($"{sam} False\n", await File.ReadAllTextAsync(Path.Combine(portal.FixtureData, "deleted")));
    }

    private async Task<int> Worker(Browser browser, string open)
    {
        (HttpStatusCode Status, string Body, Uri Address) answer = await browser.Get($"{open}/worker");
        for (int attempt = 0; answer.Status != HttpStatusCode.OK && attempt < 150; attempt++)
        {
            await Task.Delay(200);
            answer = await browser.Get($"{open}/worker");
        }

        return JsonDocument.Parse(answer.Body).RootElement.GetProperty("process").GetInt32();
    }
}
