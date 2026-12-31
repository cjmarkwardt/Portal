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
        (HttpStatusCode status, string body, Uri address) = await visitor.Get($"{app}/");
        Assert.Equal((HttpStatusCode.OK, "visitor", $"{app}/"), (status, body, address.ToString()));

        // Logging in at the module's own address holds there and everywhere else.
        using Browser member = portal.Browser();
        await portal.Account("sam@example.test");
        await member.Do($"{app}/_portal/session", new SignInRequest { Email = "sam@example.test", Password = portal.Password });
        Assert.Equal("sam@example.test", (await member.Get($"{app}/")).Body);
        Assert.True((await member.Read<MeView>($"{portal.Url}/_portal/viewer")).SignedIn);

        // Any account gets in, with no permission but those its roles grant.
        JsonElement seen = JsonDocument.Parse((await member.Get($"{app}/who")).Body).RootElement;
        Assert.Equal("sam@example.test", seen.GetProperty("email").GetString());
        Assert.Empty(seen.GetProperty("permissions").EnumerateArray());

        await member.Delete($"{portal.Url}/_portal/session");
        Assert.Equal("visitor", (await member.Get($"{app}/")).Body);

        // Another site may not act with the login: on an open module it is answered as a visitor.
        using HttpRequestMessage foreign = new(HttpMethod.Post, $"{app}/invites") { Content = JsonContent.Create(new PortalInviteOptions()) };
        foreign.Headers.Add("Origin", portal.Url);
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.Send(foreign)).Status);
        Assert.Empty(await portal.Services.GetRequiredService<IInviteStore>().List());
    }

    [Fact]
    public async Task AModulesInviteBringsPeopleIntoIt()
    {
        await using TestPortal portal = await TestPortal.Start(modules: new ModuleCatalog([Published.Open()]));
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("open");
        PortalInvite invite = await Invite(admin, app, new PortalInviteOptions { Uses = 2, AllowsSignUp = true, ReturnPath = "/who" });
        Assert.StartsWith($"{app}/?dialog=invite&code=", invite.Url);
        string code = invite.Url.Split("code=")[1];
        using Browser newcomer = portal.Browser();
        InviteCheck check = await newcomer.Read<InviteCheck>($"{portal.Url}/_portal/invite?code={code}");
        Assert.Equal("Open", check.Module);

        // Opening the link shows the web app at the module's address, where the dialog is.
        Assert.Contains("blazor.webassembly", (await newcomer.Get(invite.Url)).Body);

        // Whoever registers by it joins once the address is confirmed, which the mailed code does, leading on to the module.
        await portal.SetUpMail();
        Assert.Contains("Enter the code", (await newcomer.Do($"{portal.Url}/_portal/signup", new SignUpRequest { Invite = code, Name = "Kim", Email = "kim@example.test", Password = portal.Password })).Message);
        Assert.Empty((await admin.Read<List<PortalInvite>>($"{app}/invites")).Single().Joined);
        Reply made = await newcomer.Do($"{portal.Url}/_portal/signup/code", new CodeRequest { Code = await portal.Smtp.Code("kim@example.test") });
        Assert.Equal($"{app}/who", made.Url);
        Assert.Contains("kim@example.test", (await newcomer.Get(made.Url!)).Body);

        using Browser member = await Account(portal, "sam@example.test");
        Reply accepted = await member.Do($"{portal.Url}/_portal/invite/accept", new TokenRequest { Token = code });
        Assert.Equal($"{app}/who", accepted.Url);

        // Its uses are gone, but those who joined by it may follow it again.
        Assert.Equal(accepted.Url, (await member.Do($"{portal.Url}/_portal/invite/accept", new TokenRequest { Token = code })).Url);
        Assert.Equal(HttpStatusCode.OK, (await member.Call($"{portal.Url}/_portal/invite?code={code}")).Status);
        using Browser other = await Account(portal, "lee@example.test");
        Assert.Contains("no longer works", (await other.Post($"{portal.Url}/_portal/invite/accept", new TokenRequest { Token = code })).Message);

        PortalInvite listed = (await admin.Read<List<PortalInvite>>($"{app}/invites")).Single();
        IUserStore store = portal.Services.GetRequiredService<IUserStore>();
        string[] joined = [(await store.FindByEmail("kim@example.test"))!.Id, (await store.FindByEmail("sam@example.test"))!.Id];
        Assert.Equal(joined.Order(), listed.Joined.Order());

        // One taken back brings nobody in.
        PortalInvite members = await Invite(admin, app, new PortalInviteOptions());
        string only = members.Url.Split("code=")[1];
        using Browser stranger = portal.Browser();
        Assert.Equal($"{app}/", (await other.Do($"{portal.Url}/_portal/invite/accept", new TokenRequest { Token = only })).Url);

        Assert.Equal(HttpStatusCode.OK, (await admin.Call($"{app}/invites/{members.Id}", method: HttpMethod.Delete)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await stranger.Call($"{portal.Url}/_portal/invite?code={only}")).Status);
        Assert.Contains("no longer works", (await stranger.Post($"{portal.Url}/_portal/signup", new SignUpRequest { Invite = only, Name = "X", Email = "x@example.test", Password = portal.Password })).Message);
    }

    [Fact]
    public async Task AModulesWorkerRunsWithTheModule()
    {
        await using TestPortal portal = await TestPortal.Start(modules: new ModuleCatalog([Published.Open()]));
        using Browser admin = await portal.Admin();
        string app = portal.AppUrl("open");
        string page = $"{portal.Url}/_portal/admin/modules/open";

        Worker first = await Ask(admin, app);
        Assert.Equal(Path.Combine(portal.Config.DataFolder, "apps", "open", "data", "worker"), first.Data);
        Assert.EndsWith("OpenFixture.Worker.dll", first.Program);
        Assert.True(Alive(first.Process));

        // Saving settings does not restart the module, so the worker runs on.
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
