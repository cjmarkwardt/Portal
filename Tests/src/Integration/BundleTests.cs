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
        string list = $"{portal.Url}/admin/modules";
        string system = $"{portal.Url}/admin/system";

        (_, string offered, _) = await admin.Get(list);
        Assert.Contains("Available", offered);
        Assert.Contains("name=\"subdomain\" value=\"fixture\"", offered);
        (_, string added, _) = await admin.Submit(list, "/admin/modules/install", ("id", "sample"), ("subdomain", "demo"));
        Assert.Contains("Sample 1.0.0 installed.", added);
        Assert.Contains("Comes with the portal", added);
        await admin.Submit(list, "/admin/modules/install", ("id", "fixture"), ("subdomain", "fixture"));
        Assert.Contains("Hello", (await admin.Get($"{portal.AppUrl("demo")}/")).Body);
        Assert.DoesNotContain("Available", (await admin.Get(list)).Body);

        // One update queues the portal and its modules, and says which the new portal does not come with.
        portal.GitHub.Publish("cjmarkwardt/Portal", "1.1.0", ("sample.dll", sample, "Sample"), ("Markwardt.Portal", portal.Executable, null));
        await admin.Submit(system, "/admin/system/check");
        (_, string queued, _) = await admin.Submit(system, "/admin/system/update");
        Assert.Contains("2 updates waiting", queued);
        Assert.Contains("Fixture: Portal 1.1.0 does not come with it, so it stays at 1.0.0.", queued);
        await portal.Restart(admin);
        portal.Services.GetRequiredService<IPortalUpdater>().Apply();
        IAppStore apps = portal.Services.GetRequiredService<IAppStore>();
        Assert.Equal("1.1.0", (await apps.Find("sample"))!.Version);
        Assert.Equal("1.0.0", (await apps.Find("fixture"))!.Version);
        Assert.Contains("Hello", (await admin.Get($"{portal.AppUrl("demo")}/")).Body);

        portal.GitHub.Publish("cjmarkwardt/Portal", "1.2.0", ("sample.dll", sample, "Sample"), ("Markwardt.Portal", portal.Executable, null));
        await admin.Submit(system, "/admin/system/check");
        await admin.Submit(system, "/admin/system/update");
        Assert.Equal("1.2.0", (await apps.Find("sample"))!.PendingVersion);
        await admin.Submit(system, "/admin/system/cancel");
        Assert.Null((await apps.Find("sample"))!.PendingVersion);

        (_, string removed, _) = await admin.Submit($"{list}/fixture", "/admin/modules/fixture/delete");
        Assert.Contains("Uninstalled.", removed);
        Assert.Contains("name=\"subdomain\" value=\"fixture\"", removed);
    }
}
