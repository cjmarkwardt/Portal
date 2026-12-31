namespace Markwardt.Portal.Tests.Integration;

public sealed class OpenModuleTests
{
    [Fact]
    public async Task AnOpenModuleLetsAnyoneInAndKnowsWhoIsSignedIn()
    {
        await using TestPortal portal = await TestPortal.Start(modules: new ModuleCatalog([Published.Open()]));
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("open");

        using Browser visitor = portal.Browser();
        (HttpStatusCode status, string body, Uri address) = await Open(visitor, $"{app}/");
        Assert.Equal((HttpStatusCode.OK, "visitor", $"{app}/"), (status, body, address.ToString()));

        // Having been asked once, it is left alone for a while.
        Assert.Equal("visitor", (await Open(visitor, $"{app}/")).Body);
        Assert.Equal("visitor", (await visitor.Get($"{app}/")).Body);

        // Signing in from the module leads back to it.
        using Browser member = await Account(portal, "sam@example.test");
        Assert.Equal("sam@example.test", (await Open(member, $"{app}/")).Body);
        using Browser signing = portal.Browser();
        (_, _, Uri login) = await Open(signing, $"{app}/{PortalProtocol.ReservedPath.TrimStart('/')}/signin?return=%2Fwho");
        Assert.Equal(("portal.portal.test", "/login"), (login.Host, login.AbsolutePath));
        await signing.Do($"{portal.Url}/api/session", new SignInRequest { Email = "sam@example.test", Password = portal.Password });
        (_, string who, Uri back) = await Open(signing, $"{app}/_portal/signin?return=%2Fwho");
        Assert.Equal("/who", back.AbsolutePath);

        // Any account gets in, with no permission but those its roles grant, and the list of what it can open.
        JsonElement seen = JsonDocument.Parse(who).RootElement;
        Assert.Equal("sam@example.test", seen.GetProperty("email").GetString());
        Assert.Empty(seen.GetProperty("permissions").EnumerateArray());
        Assert.Equal(["Open"], seen.GetProperty("apps").EnumerateArray().Select(name => name.GetString()));
        ModuleLink link = (await signing.Read<MeView>($"{portal.Url}/api/me")).Modules.Single();
        Assert.Equal($"{app}/_portal/signin?return=%2F", link.Url);

        // A browser that was a visitor a moment ago is signed in when it comes by that address.
        using Browser later = portal.Browser();
        Assert.Equal("visitor", (await Open(later, $"{app}/")).Body);
        await later.Do($"{portal.Url}/api/session", new SignInRequest { Email = "sam@example.test", Password = portal.Password });
        Assert.Equal("sam@example.test", (await Open(later, link.Url)).Body);

        // Signing out of the portal makes a visitor of them again.
        await member.Delete($"{portal.Url}/api/session");
        Assert.Equal("visitor", (await Open(member, $"{app}/")).Body);

        // Another site may not act with the sign-in.
        using HttpRequestMessage foreign = new(HttpMethod.Post, $"{app}/invites") { Content = JsonContent.Create(new PortalInviteOptions()) };
        foreign.Headers.Add("Origin", "http://evil.test");
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.Send(foreign)).Status);
        Assert.Empty(await portal.Services.GetRequiredService<IInviteStore>().List());
    }

    [Fact]
    public async Task AModulesInviteBringsPeopleIntoIt()
    {
        await using TestPortal portal = await TestPortal.Start(modules: new ModuleCatalog([Published.Open()]));
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("open");
        await Open(admin, $"{app}/");

        PortalInvite invite = await Invite(admin, app, new PortalInviteOptions { Uses = 2, AllowsSignUp = true, ReturnPath = "/who" });
        string code = invite.Url.Split("code=")[1];
        using Browser newcomer = portal.Browser();
        InviteCheck check = await newcomer.Read<InviteCheck>($"{portal.Url}/api/invite?code={code}");
        Assert.Equal("Open", check.Module);

        // Whoever signs up by it joins once the address is confirmed, which the mailed link does, leading on to the module.
        await portal.SetUpMail();
        Assert.Contains("Check your mail", (await newcomer.Do($"{portal.Url}/api/signup", new SignUpRequest { Code = code, Name = "Kim", Email = "kim@example.test", Password = portal.Password })).Message);
        Assert.Empty((await admin.Read<List<PortalInvite>>($"{app}/invites")).Single().Joined);
        string token = Regex.Match(await portal.Smtp.Receive("kim@example.test", "/confirm?token="), "/confirm\\?token=([A-Za-z0-9_-]+)").Groups[1].Value;
        Reply made = await newcomer.Do($"{portal.Url}/api/confirm", new ConfirmRequest { Token = token, Password = portal.Password });
        Assert.Equal($"{app}/_portal/signin?return=%2Fwho", made.Url);
        Assert.Contains("kim@example.test", (await Open(newcomer, made.Url!)).Body);

        using Browser member = await Account(portal, "sam@example.test");
        Reply accepted = await member.Do($"{portal.Url}/api/invite/accept", new TokenRequest { Token = code });
        Assert.Equal($"{app}/_portal/signin?return=%2Fwho", accepted.Url);

        // Its uses are gone, but those who joined by it may follow it again.
        Assert.Equal(accepted.Url, (await member.Do($"{portal.Url}/api/invite/accept", new TokenRequest { Token = code })).Url);
        Assert.Equal(HttpStatusCode.OK, (await member.Call($"{portal.Url}/api/invite?code={code}")).Status);
        using Browser other = await Account(portal, "lee@example.test");
        Assert.Contains("no longer works", (await other.Post($"{portal.Url}/api/invite/accept", new TokenRequest { Token = code })).Message);

        PortalInvite listed = (await admin.Read<List<PortalInvite>>($"{app}/invites")).Single();
        IUserStore store = portal.Services.GetRequiredService<IUserStore>();
        string[] joined = [(await store.FindByEmail("kim@example.test"))!.Id, (await store.FindByEmail("sam@example.test"))!.Id];
        Assert.Equal(joined.Order(), listed.Joined.Order());

        // One taken back brings nobody in.
        PortalInvite members = await Invite(admin, app, new PortalInviteOptions());
        string only = members.Url.Split("code=")[1];
        using Browser stranger = portal.Browser();
        Assert.Equal($"{app}/_portal/signin?return=%2F", (await other.Do($"{portal.Url}/api/invite/accept", new TokenRequest { Token = only })).Url);

        Assert.Equal(HttpStatusCode.OK, (await admin.Call($"{app}/invites/{members.Id}", method: HttpMethod.Delete)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await stranger.Call($"{portal.Url}/api/invite?code={only}")).Status);
        Assert.Contains("no longer works", (await stranger.Post($"{portal.Url}/api/signup", new SignUpRequest { Code = only, Name = "X", Email = "x@example.test", Password = portal.Password })).Message);
    }

    [Fact]
    public async Task AModulesWorkerRunsWithTheModule()
    {
        await using TestPortal portal = await TestPortal.Start(modules: new ModuleCatalog([Published.Open()]));
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("open");
        string page = $"{portal.Url}/api/admin/modules/open";

        Worker first = await Ask(admin, app);
        Assert.Equal(Path.Combine(portal.Config.DataFolder, "apps", "open", "data", "worker"), first.Data);
        Assert.EndsWith("OpenFixture.Worker.dll", first.Program);
        Assert.True(Alive(first.Process));

        // Making the module's web app anew leaves the worker's program as it is, so it may run on.
        await admin.Do($"{page}/settings", new SettingsRequest());
        Assert.True(Alive((await Ask(admin, app)).Process));

        await admin.Do($"{page}/disable");
        await Ended(first.Process);
        await admin.Do($"{page}/enable");
        Worker second = await Ask(admin, app);
        Assert.NotEqual(first.Process, second.Process);

        await portal.Restart();
        await Ended(second.Process);
        using Browser again = await portal.SignedIn("admin@example.test");
        Assert.NotEqual(second.Process, (await Ask(again, app)).Process);
    }

    private static async Task<(HttpStatusCode Status, string Body, Uri Address)> Open(Browser browser, string url)
    {
        using HttpRequestMessage navigation = new(HttpMethod.Get, url);
        navigation.Headers.Add("Sec-Fetch-Dest", "document");
        navigation.Headers.Accept.ParseAdd("text/html");
        return await browser.Send(navigation);
    }

    private static async Task<Browser> Account(TestPortal portal, string email)
    {
        await portal.Account(email);
        return await portal.SignedIn(email);
    }

    private static async Task<PortalInvite> Invite(Browser browser, string app, PortalInviteOptions options)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, $"{app}/invites") { Content = JsonContent.Create(options) };
        request.Headers.Add("Origin", app);
        (HttpStatusCode status, string body, _) = await browser.Send(request);
        Assert.True(status == HttpStatusCode.OK, $"{status}: {body}");
        return JsonSerializer.Deserialize<PortalInvite>(body, JsonSerializerOptions.Web)!;
    }

    private static async Task<Worker> Ask(Browser browser, string app)
    {
        await Open(browser, $"{app}/");
        Stopwatch waited = Stopwatch.StartNew();
        while (true)
        {
            (HttpStatusCode status, string body) = await browser.Call($"{app}/worker");
            if (status == HttpStatusCode.OK)
            {
                return JsonSerializer.Deserialize<Worker>(body, JsonSerializerOptions.Web)!;
            }

            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), $"The worker did not answer: {status} {body}");
            await Task.Delay(100);
        }
    }

    private static bool Alive(int process)
    {
        try
        {
            using Process found = Process.GetProcessById(process);
            return !found.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task Ended(int process)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (Alive(process))
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), "The worker did not end.");
            await Task.Delay(100);
        }
    }

    private sealed record Worker
    {
        public required int Process { get; init; }

        public required string Data { get; init; }

        public required string Program { get; init; }
    }
}
