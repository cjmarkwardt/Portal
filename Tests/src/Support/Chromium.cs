namespace Markwardt.Portal.Tests;

/// <summary>
/// A headless Chromium with one page, which finds the portal's names on this machine and nothing else, and reaches no
/// runner of this machine's.
/// </summary>
internal sealed class Chromium : IAsyncDisposable
{
    private readonly ConcurrentQueue<string> log = new();

    private IPlaywright? playwright;
    private IBrowser? browser;
    private IBrowserContext context = null!;

    private Chromium()
    {
    }

    /// <summary>Gets the page.</summary>
    public IPage Page { get; private set; } = null!;

    /// <summary>Gets what the pages said and failed at, to explain a failure with.</summary>
    public string Log => string.Join('\n', log.TakeLast(60));

    /// <summary>Starts the browser, which trusts the certificate with the given public key.</summary>
    public static async Task<Chromium> Start(string fingerprint)
    {
        Chromium chromium = new();
        try
        {
            await chromium.Launch(fingerprint).WaitAsync(TimeSpan.FromSeconds(60));
            return chromium;
        }
        catch
        {
            await chromium.DisposeAsync();
            throw;
        }
    }

    /// <summary>Gives the page an authenticator that keeps passkeys and says it has checked who holds it.</summary>
    /// <returns>A way to ask what it keeps: the passkeys, one object each.</returns>
    public async Task<Func<Task<IReadOnlyList<JsonElement>>>> AddAuthenticator()
    {
        ICDPSession devtools = await context.NewCDPSessionAsync(Page);
        await devtools.SendAsync("WebAuthn.enable");
        JsonElement? added = await devtools.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new { protocol = "ctap2", transport = "internal", hasResidentKey = true, hasUserVerification = true, isUserVerified = true, automaticPresenceSimulation = true },
        });
        string id = added!.Value.GetProperty("authenticatorId").GetString()!;
        return async () =>
        {
            JsonElement? kept = await devtools.SendAsync("WebAuthn.getCredentials", new Dictionary<string, object> { ["authenticatorId"] = id });
            return [.. kept!.Value.GetProperty("credentials").EnumerateArray()];
        };
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (browser is not null)
            {
                await browser.CloseAsync().WaitAsync(TimeSpan.FromSeconds(15));
            }
        }
        finally
        {
            // Ends the driver, and with it any browser still there.
            playwright?.Dispose();
        }
    }

    private async Task Launch(string fingerprint)
    {
        // Either would open a window.
        Environment.SetEnvironmentVariable("PWDEBUG", null);
        Dictionary<string, string> environment = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
            .Where(entry => (string)entry.Key is not ("DISPLAY" or "WAYLAND_DISPLAY"))
            .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        try
        {
            playwright = await Playwright.CreateAsync();
            browser = await playwright.Chromium.LaunchAsync(new()
            {
                Headless = true,
                Timeout = 30_000,
                Env = environment,
                Args =
                [
                    // Dev's pages look for a runner on this computer, which may be the real one of whoever runs the tests,
                    // so those ports lead nowhere. Playwright's own routing would answer preflights itself.
                    "--host-resolver-rules=MAP *.portal.test 127.0.0.1, MAP portal.test 127.0.0.1, MAP 127.0.0.1:478?? ~NOTFOUND, MAP localhost:478?? ~NOTFOUND, MAP [::1]:478?? ~NOTFOUND, MAP * ~NOTFOUND",
                    $"--ignore-certificate-errors-spki-list={fingerprint}",
                    "--no-proxy-server",
                ],
            });
        }
        catch (PlaywrightException exception)
        {
            string folder = AppContext.BaseDirectory;
            throw new InvalidOperationException(
                $"""
                Chromium for the browser tests did not start. If it is not installed, run:
                  pwsh {folder}playwright.ps1 install --only-shell chromium
                or, without PowerShell:
                  {folder}.playwright/node/linux-x64/node {folder}.playwright/package/cli.js install --only-shell chromium
                A system that lacks its libraries also takes --with-deps.
                """,
                exception);
        }

        context = await browser.NewContextAsync();
        context.SetDefaultTimeout(30_000);
        context.SetDefaultNavigationTimeout(30_000);

        Page = await context.NewPageAsync();
        Page.Console += (_, message) => log.Enqueue($"console {message.Type}: {message.Text}");
        Page.PageError += (_, error) => log.Enqueue($"error: {error}");
        Page.Response += (_, response) =>
        {
            if (response.Status >= 400)
            {
                log.Enqueue($"{response.Status} {response.Request.Method} {response.Url}");
            }
        };

        await CheckRunnersUnreachable();
    }

    // Stands where a runner would and makes sure that nothing gets there, before any page of the portal is shown.
    private async Task CheckRunnersUnreachable()
    {
        using TcpListener canary = Canary();
        await Page.EvaluateAsync("url => fetch(url, { mode: 'no-cors', signal: AbortSignal.timeout(5000) }).catch(() => null)", $"http://127.0.0.1:{((IPEndPoint)canary.LocalEndpoint).Port}/");
        if (canary.Pending())
        {
            throw new InvalidOperationException("The browser reaches this computer's runner ports, which it must not.");
        }
    }

    private TcpListener Canary()
    {
        for (int port = 47899; ; port--)
        {
            TcpListener listener = new(IPAddress.Loopback, port);
            try
            {
                listener.Start();
                return listener;
            }
            catch (SocketException) when (port > 47850)
            {
                listener.Dispose();
            }
        }
    }
}
