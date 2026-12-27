namespace Markwardt.Portal.Tests.Integration;

public sealed class ModuleTests
{
    [Fact]
    public async Task AModuleThatFailsIsHeldBackAndTheOthersGoOn()
    {
        await using TestPortal portal = await TestPortal.Start();
        portal.GitHub.Publish("owner/fixture", "v1.0.0", await Published.Fixture());
        await portal.Release("v1.0.0");
        using Browser admin = await portal.Admin();
        IAppManager apps = portal.Services.GetRequiredService<IAppManager>();
        await apps.Add("owner/fixture", "fixture");
        await apps.Add("owner/sample", "sample");
        string app = portal.AppUrl("fixture");
        string page = $"{portal.Url}/api/admin/modules/fixture";

        // The code stays loaded when the app is restarted: only its web app is made anew.
        Assert.Equal("first 1", (await admin.Get($"{app}/")).Body);
        await admin.Do($"{page}/settings", new SettingsRequest { Values = new Dictionary<string, string> { ["word"] = "second" } });
        Assert.Equal("second 2", (await admin.Get($"{app}/")).Body);

        // An exception of a request ends that request only.
        (HttpStatusCode thrown, _, _) = await admin.Get($"{app}/throw");
        Assert.Equal(HttpStatusCode.InternalServerError, thrown);
        Assert.Contains("asked to throw", await apps.Log("fixture"));
        Assert.Equal("second 3", (await admin.Get($"{app}/")).Body);

        // What does not load is not queued.
        portal.GitHub.Publish("owner/fixture", "v1.1.0", await Published.Fixture("load"));
        PortalException refused = await Assert.ThrowsAsync<PortalException>(() => apps.Queue("fixture"));
        Assert.Contains("told not to load", refused.Message);
        portal.GitHub.Publish("owner/fixture", "v1.2.0", [0, 1, 2]);
        await Assert.ThrowsAsync<PortalException>(() => apps.Queue("fixture"));

        // What only fails once it starts goes back to the old version, and the other update stays.
        portal.GitHub.Publish("owner/fixture", "v1.3.0", await Published.Fixture("start"));
        await portal.Release("v1.3.0");
        await apps.Queue("fixture");
        await apps.Queue("sample");
        Assert.Equal(2, (await admin.Read<SystemView>($"{portal.Url}/api/admin/system")).Waiting.Count);
        Assert.Empty(await apps.Verify());
        await portal.Restart(admin);

        ModuleDetail failed = await admin.Read<ModuleDetail>(page);
        Assert.Contains("did not start, so 1.0.0 was restored", failed.Module.Error);
        Assert.Equal("1.0.0", failed.Module.Version);
        Assert.Equal("second 1", (await admin.Get($"{app}/")).Body);
        Assert.Equal("1.3.0", (await admin.Read<ModuleDetail>($"{portal.Url}/api/admin/modules/sample")).Module.Version);
    }

    [Fact]
    public async Task ModulesThatTookThePortalDownAreHeldBack()
    {
        await using TestPortal portal = await TestPortal.Start();
        portal.GitHub.Publish("owner/fixture", "v1.0.0", await Published.Fixture());
        IAppManager apps = portal.Services.GetRequiredService<IAppManager>();
        await apps.Add("owner/fixture", "fixture");
        portal.GitHub.Publish("owner/fixture", "v2.0.0", await Published.Fixture());
        await apps.Queue("fixture");
        ICrashLog crashes = portal.Services.GetRequiredService<ICrashLog>();

        // As if the portal had ended while the queued version was starting.
        await crashes.Starting("fixture", "2.0.0");
        await portal.Restart();
        AppRecord kept = (await portal.Services.GetRequiredService<IAppStore>().Find("fixture"))!;
        Assert.Equal(("1.0.0", null, true), (kept.Version, kept.PendingVersion, kept.IsEnabled));
        Assert.Contains("2.0.0 took the portal down", kept.Error);
        Assert.Equal(AppState.Running, portal.Services.GetRequiredService<IAppManager>().State("fixture"));

        for (int crash = 0; crash < 3; crash++)
        {
            portal.Services.GetRequiredService<ICrashLog>().Crashed("fixture");
        }

        await portal.Restart();
        AppRecord off = (await portal.Services.GetRequiredService<IAppStore>().Find("fixture"))!;
        Assert.False(off.IsEnabled);
        Assert.Contains("turned off", off.Error);
        Assert.Equal(AppState.Stopped, portal.Services.GetRequiredService<IAppManager>().State("fixture"));

        // Starting it again gives it another chance.
        await portal.Services.GetRequiredService<IAppManager>().Start("fixture");
        await portal.Restart();
        Assert.Equal(AppState.Running, portal.Services.GetRequiredService<IAppManager>().State("fixture"));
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

    private sealed class Standalone : IPortalModule
    {
        public void Use(WebApplication app)
            => app.MapGet("/", async (PortalUser user, IPortal portal) =>
            {
                await portal.Mail.Send("a@example.test", "Subject", "Text");
                return $"{user.Email} {(await portal.Users.List()).Count}";
            }).RequirePermission("anything");
    }
}
