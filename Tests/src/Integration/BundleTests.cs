namespace Markwardt.Portal.Tests.Integration;

public sealed class BundleTests
{
    [Fact]
    public async Task ModulesOfThePortalAreInstalledUpdatedWithItAndUninstalled()
    {
        await using TestPortal portal = await TestPortal.Start(installed: true);
        byte[] sample = await Published.Sample();
        byte[] fixture = await Published.Fixture();
        portal.GitHub.Publish("cjmarkwardt/Portal", "1.0.0", ("sample.dll", sample, "Sample"), ("fixture.dll", fixture, "Fixture"), ("Markwardt.Portal", portal.Executable, null));
        using Browser admin = await portal.Admin();
        string list = $"{portal.Url}/api/admin/modules";
        string system = $"{portal.Url}/api/admin/system";

        Assert.Equal(["fixture", "sample"], (await admin.Read<ModulesView>(list)).Available.Select(module => module.Id).Order());
        Assert.Contains("Sample 1.0.0 installed.", (await admin.Do($"{list}/install", new InstallRequest { Id = "sample", Subdomain = "demo" })).Message);
        Assert.True((await admin.Read<ModuleDetail>($"{list}/sample")).IsBundled);
        await admin.Do($"{list}/install", new InstallRequest { Id = "fixture", Subdomain = "fixture" });
        // Opening it carries the portal's sign-in over, after which it answers.
        Assert.Equal(HttpStatusCode.OK, (await admin.Get($"{portal.AppUrl("demo")}/")).Status);
        Assert.Contains("admin@example.test", (await admin.Call($"{portal.AppUrl("demo")}/api/home")).Body);
        Assert.Empty((await admin.Read<ModulesView>(list)).Available);

        // One update queues the portal and its modules, and says which the new portal does not come with.
        portal.GitHub.Publish("cjmarkwardt/Portal", "1.1.0", ("sample.dll", sample, "Sample"), ("Markwardt.Portal", portal.Executable, null));
        await admin.Do($"{system}/check");
        Reply queued = await admin.Post($"{system}/update");
        Assert.Contains("Fixture: Portal 1.1.0 does not come with it, so it stays at 1.0.0.", queued.Message);
        Assert.Equal(2, (await admin.Read<SystemView>(system)).Waiting.Count);
        await portal.Restart(admin);
        portal.Services.GetRequiredService<IPortalUpdater>().Apply();
        IAppStore apps = portal.Services.GetRequiredService<IAppStore>();
        Assert.Equal("1.1.0", (await apps.Find("sample"))!.Version);
        Assert.Equal("1.0.0", (await apps.Find("fixture"))!.Version);
        Assert.Equal(HttpStatusCode.OK, (await admin.Get($"{portal.AppUrl("demo")}/")).Status);

        portal.GitHub.Publish("cjmarkwardt/Portal", "1.2.0", ("sample.dll", sample, "Sample"), ("Markwardt.Portal", portal.Executable, null));
        await admin.Do($"{system}/check");
        await admin.Post($"{system}/update");
        Assert.Equal("1.2.0", (await apps.Find("sample"))!.PendingVersion);
        await admin.Do($"{system}/cancel");
        Assert.Null((await apps.Find("sample"))!.PendingVersion);

        Assert.Contains("Uninstalled.", (await admin.Do($"{list}/fixture/delete", new UninstallRequest())).Message);
        ModulesView after = await admin.Read<ModulesView>(list);
        Assert.Equal(["sample"], after.Modules.Select(module => module.Id));
    }
}
