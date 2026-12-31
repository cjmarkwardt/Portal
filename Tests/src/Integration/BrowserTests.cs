namespace Markwardt.Portal.Tests.Integration;

/// <summary>
/// The web app in a real browser, over HTTPS: one login across <c>www</c> and a module's address, and nothing for
/// another subdomain. Dev is the module with pages; the fixture has a change and a WebSocket to aim at.
/// </summary>
public sealed class BrowserTests : IAsyncLifetime
{
    private readonly TlsFront front = new();
    private readonly RequestLog requests = new();

    private TestPortal portal = null!;
    private Chromium chromium = null!;

    static BrowserTests()
    {
        // Dev's worker, which the portal starts with its own environment, runs without isolation and with the
        // stand-in engine.
        Environment.SetEnvironmentVariable("DEV_SANDBOX", "direct");
        Environment.SetEnvironmentVariable("DEV_STAND_IN", "1");

        // The first load of a page starts .NET in the browser, which a busy computer is slow at.
        Assertions.SetDefaultExpectTimeout(30_000);
    }

    private IPage Page => chromium.Page;

    private ILocator AccountButton => Page.Locator("button.account-button.me");

    private ILocator Menu => Page.Locator("#account-menu");

    public async Task InitializeAsync()
    {
        // Nothing disposes of a test that failed to start, so it does so itself.
        try
        {
            portal = await TestPortal.Start(
                modules: new ModuleCatalog([.. ModuleCatalog.BuiltIn().Modules, Published.Fixture()]),
                also: services => services.AddSingleton<IStartupFilter>(requests),
                securePort: front.Port);
            front.Target = portal.Config.Port;
            chromium = await Chromium.Start(front.Fingerprint);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (chromium is not null)
            {
                await chromium.DisposeAsync();
            }
        }
        finally
        {
            if (portal is not null)
            {
                await portal.DisposeAsync();
            }

            await front.DisposeAsync();
        }
    }

    [Theory]
    [InlineData("www", "dev")]
    [InlineData("dev", "www")]
    public Task RegisteringWithTheMailedCodeLogsInEverywhere(string here, string there)
        => Bounded(async () =>
        {
            await portal.SetUpMail();
            await Open(here);
            await FromMenu("Register");
            await Page.FillAsync("#register-name", "Kim");
            await Page.FillAsync("#register-email", "kim@example.test");
            await Page.FillAsync("#register-password", portal.Password);
            await Dialog("Register").GetByRole(AriaRole.Button, new() { Name = "Register" }).ClickAsync();
            await Assertions.Expect(Page.Locator("#register-code")).ToBeVisibleAsync();
            string code = await portal.Smtp.Code("kim@example.test");

            await Page.FillAsync("#register-code", code == "000000" ? "111111" : "000000");
            await Dialog("Register").GetByRole(AriaRole.Button, new() { Name = "Confirm" }).ClickAsync();
            await Assertions.Expect(Dialog("Register").Locator(".flash.bad")).ToBeVisibleAsync();
            await Page.FillAsync("#register-code", code);
            await Dialog("Register").GetByRole(AriaRole.Button, new() { Name = "Confirm" }).ClickAsync();

            await LoggedInOnTheSamePage(here);
            await Open(there);
            await LoggedIn();
        });

    [Theory]
    [InlineData("www", "dev")]
    [InlineData("dev", "www")]
    public Task OneLoginAndOneLogoutCoverBothAddresses(string here, string there)
        => Bounded(async () =>
        {
            await portal.Account("kim@example.test", "Kim");
            await Open(there);
            await LoggedOut();

            await Open(here);
            await LogIn();
            await LoggedInOnTheSamePage(here);
            BrowserContextCookiesResult cookie = Assert.Single(await Page.Context.CookiesAsync(), one => one.Name == "__Secure-portal_session");
            Assert.Equal(".portal.test", cookie.Domain);
            Assert.True(cookie.Secure);
            Assert.True(cookie.HttpOnly);

            await Open(there);
            await LoggedIn();
            await LogOut();
            Assert.DoesNotContain(await Page.Context.CookiesAsync(), one => one.Name == "__Secure-portal_session");
            await Open(here);
            await LoggedOut();
        });

    [Theory]
    [InlineData("www", "dev")]
    [InlineData("dev", "www")]
    public Task APasskeyMadeAtOneAddressWorksAtTheOther(string madeAt, string usedAt)
        => Bounded(async () =>
        {
            await portal.Account("kim@example.test", "Kim");
            Func<Task<IReadOnlyList<JsonElement>>> passkeys = await chromium.AddAuthenticator();
            await Open(madeAt);
            await LogIn();
            await LoggedIn();

            await FromMenu("Account");
            await Dialog("Account").GetByRole(AriaRole.Button, new() { Name = "Add Passkey" }).ClickAsync();
            await Page.FillAsync("#passkey-name", "Test Key");
            await Page.FillAsync("#passkey-password", portal.Password);
            await Dialog("Add Passkey").GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
            await Assertions.Expect(Dialog("Account").GetByRole(AriaRole.Cell).Filter(new() { HasText = "Test Key" })).ToBeVisibleAsync();
            Assert.Equal("portal.test", Assert.Single(await passkeys()).GetProperty("rpId").GetString());
            await Dialog("Account").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
            await BackAt($"{Origin(madeAt)}/");
            await LogOut();

            await Open(usedAt);
            await LoggedOut();
            await FromMenu("Login");
            await Dialog("Login").GetByRole(AriaRole.Button, new() { Name = "Login With Passkey" }).ClickAsync();
            await LoggedInOnTheSamePage(usedAt);

            // The passkey also says who it is again, in place of the password.
            await FromMenu("Account");
            await Dialog("Account").GetByRole(AriaRole.Button, new() { Name = "Change Password" }).ClickAsync();
            await Page.FillAsync("#fresh", "another long password");
            await Page.FillAsync("#again", "another long password");
            await Dialog("Change Password").GetByRole(AriaRole.Button, new() { Name = "Use Passkey" }).ClickAsync();
            await Assertions.Expect(Dialog("Account").GetByRole(AriaRole.Status)).ToContainTextAsync("Password changed");
        });

    [Fact]
    public Task AnotherSubdomainCannotChangeAnythingOrOpenASocketWithTheLogin()
        => Bounded(async () =>
        {
            await portal.Account("kim@example.test", "Kim", new HeldRole("fixture", "reader"));
            string visits = Path.Combine(portal.Services.GetRequiredService<IAppFolders>().Data("fixture"), "visits");
            string www = Origin("www");
            string fixture = Origin("fixture");
            string foreign = $"https://{TlsFront.Foreign}:{front.Port}";
            await Open("www");
            await LogIn();
            await LoggedIn();

            // From the module's own page both work, so that what follows is refused for where it comes from alone.
            await Page.GotoAsync($"{fixture}/who");
            Assert.Contains("kim@example.test", await Page.InnerTextAsync("body"));
            Assert.Equal(200, await Page.EvaluateAsync<int>("async () => (await fetch('/visit', { method: 'POST' })).status"));
            Assert.Equal("echo hello", await Socket(fixture));
            Assert.Equal("1", await File.ReadAllTextAsync(visits));

            await Page.GotoAsync($"{foreign}/");
            Assert.Equal("Another Site", await Page.TitleAsync());

            // Sent as they are, without asking first: the login cookie goes with them, as the sites are of one domain.
            string[] targets = [$"{www}/_portal/session/everywhere", $"{fixture}/_portal/session/everywhere", $"{fixture}/visit"];
            foreach (string target in targets)
            {
                await Page.EvaluateAsync("url => fetch(url, { method: 'POST', mode: 'no-cors', credentials: 'include' })", target);
            }

            // With the portal's header the browser asks first, and is not allowed to send.
            Assert.Equal("blocked", await Page.EvaluateAsync<string>(
                "url => fetch(url, { method: 'POST', credentials: 'include', headers: { 'X-Portal': '1' } }).then(() => 'sent', () => 'blocked')",
                $"{www}/_portal/session/everywhere"));

            Assert.Equal("refused", await Socket(fixture));

            // A form that posts itself, which leaves the page.
            await Page.RunAndWaitForResponseAsync(
                () => Page.EvaluateAsync("url => { const form = document.createElement('form'); form.method = 'post'; form.action = url; document.body.append(form); form.submit(); }", $"{www}/_portal/session/everywhere"),
                response => response.Request.Method == "POST");

            RequestLog.Arrival[] refused = [.. requests.Arrivals.Where(arrival => arrival.Origin == foreign && arrival.Method != "OPTIONS")];
            Assert.Equal(
                [
                    "GET fixture.portal.test/socket",
                    "POST fixture.portal.test/_portal/session/everywhere",
                    "POST fixture.portal.test/visit",
                    "POST www.portal.test/_portal/session/everywhere",
                    "POST www.portal.test/_portal/session/everywhere",
                ],
                refused.Select(arrival => $"{arrival.Method} {arrival.Host}{arrival.Path}").Order(StringComparer.Ordinal));
            Assert.All(refused, arrival => Assert.True(arrival.HadSession && arrival.Status is >= 400 and < 500, arrival.ToString()));

            Assert.Equal("1", await File.ReadAllTextAsync(visits));
            await Open("www");
            await LoggedIn();
        });

    // Ends a test that hangs, and says what the browser saw when one fails.
    private async Task Bounded(Func<Task> steps)
    {
        try
        {
            await steps().WaitAsync(TimeSpan.FromSeconds(90));
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"{exception.Message}\nAt {Page.Url}. The browser saw:\n{chromium.Log}", exception);
        }
    }

    private string Origin(string subdomain)
        => portal.AppUrl(subdomain);

    private Task Open(string subdomain)
        => Page.GotoAsync($"{Origin(subdomain)}/");

    private ILocator Dialog(string title)
        => Page.GetByRole(AriaRole.Dialog, new() { Name = title, Exact = true });

    // Opens the account menu and chooses a link or button of it.
    private async Task FromMenu(string entry)
    {
        await AccountButton.ClickAsync();
        await Menu.GetByText(entry, new() { Exact = true }).ClickAsync();
    }

    private async Task LogIn()
    {
        string address = Page.Url;
        await FromMenu("Login");
        await Page.FillAsync("#login-email", "kim@example.test");
        await Page.FillAsync("#login-password", portal.Password);
        await Dialog("Login").GetByRole(AriaRole.Button, new() { Name = "Login", Exact = true }).ClickAsync();
        await BackAt(address);
    }

    // Closing a dialog goes back in the history, which the next move must not overtake.
    private async Task BackAt(string address)
    {
        await Assertions.Expect(Page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        await Assertions.Expect(Page).ToHaveURLAsync(address);
    }

    private async Task LogOut()
    {
        await FromMenu("Logout");
        await LoggedOut();
    }

    // The account's name on the menu's button; Dev lists its agents only for someone it sees logged in.
    private async Task LoggedIn()
    {
        await Assertions.Expect(AccountButton).ToHaveAttributeAsync("title", "Kim");
        if (new Uri(Page.Url).Host.StartsWith("dev.", StringComparison.Ordinal))
        {
            await Assertions.Expect(Menu.Locator("a", new() { HasText = "Agents" })).ToHaveCountAsync(1);
        }
    }

    private async Task LoggedOut()
    {
        await Assertions.Expect(Menu.Locator("a", new() { HasText = "Login" })).ToHaveCountAsync(1);
        await Assertions.Expect(Menu.Locator("a", new() { HasText = "Agents" })).ToHaveCountAsync(0);
    }

    // The dialog closes and the page behind fills in, at the address it had.
    private async Task LoggedInOnTheSamePage(string subdomain)
    {
        await LoggedIn();
        await BackAt($"{Origin(subdomain)}/");
    }

    // Says hello over a WebSocket of the module's, from the page shown.
    private Task<string> Socket(string origin)
        => Page.EvaluateAsync<string>(
            """
            url => new Promise(done => {
                const socket = new WebSocket(url);
                socket.onopen = () => socket.send('hello');
                socket.onmessage = message => { done('echo ' + message.data); socket.close(); };
                socket.onerror = () => done('refused');
                setTimeout(() => done('nothing'), 10000);
            })
            """,
            $"wss{origin[5..]}/socket");
}
