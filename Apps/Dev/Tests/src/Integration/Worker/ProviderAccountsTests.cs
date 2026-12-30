namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ProviderAccountsTests : IAsyncLifetime
{
    private readonly string folder = Directory.CreateTempSubdirectory("devw-").FullName;

    private readonly Mock<IProviderCli> cli = new();

    private ProviderAccounts accounts = null!;

    public async Task InitializeAsync()
    {
        await Tool("claude", """
            case "$*" in
              "auth status") if [ -f "$0.in" ]; then echo '{"loggedIn":true,"email":"a@example.test","subscriptionType":"max"}'; else echo '{"loggedIn":false}'; exit 1; fi;;
              "auth logout") rm "$0.in";;
              "auth login --claudeai")
                echo "If the browser didn't open, visit:"; echo "https://example.test/authorize?state=1"; printf 'Paste code here if prompted > '
                while read -r code; do
                  case "$code" in
                    "good#code") touch "$0.in"; echo "Login successful."; exit 0;;
                    "used#code") echo "That code wasn't accepted."; exit 1;;
                    *) echo "That doesn't look like the full code."; printf 'Paste code here if prompted > ';;
                  esac
                done;;
            esac
            """);
        await Tool("codex", """
            case "$*" in
              "login status") if [ -f "$0.in" ]; then echo "Logged in using ChatGPT"; else echo "Not logged in"; exit 1; fi;;
              "login --device-auth")
                printf '1. Open\n   \033[94mhttps://example.test/device\033[0m\n2. Enter\n   \033[94mAB12-CD345\033[0m\n'
                while [ ! -f "$0.approved" ]; do sleep 0.1; done; touch "$0.in";;
            esac
            """);
        ProviderCli real = new();
        cli.Setup(item => item.Find(It.IsAny<string>())).Returns((string name) => Path.Combine(folder, name));
        cli.Setup(item => item.Run(It.Is<string>(command => command != "bash"), It.IsAny<IReadOnlyList<string>>(), It.IsAny<TimeSpan>(), It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()))
            .Returns((string command, IReadOnlyList<string> arguments, TimeSpan limit, IReadOnlyDictionary<string, string>? variables, CancellationToken cancellation) => real.Run(command, arguments, limit, variables, cancellation));
        accounts = new(cli.Object, new SignInFolders(new WorkerOptions { Socket = "s", Data = folder }));
    }

    public async Task DisposeAsync()
    {
        await accounts.DisposeAsync();
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task ClaudeIsSignedInWithTheCodeItsPageGives()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ProviderState waiting = await Take(ProviderAction.SignIn, ProviderKind.Claude);
        Assert.Equal(("https://example.test/authorize?state=1", true, false), (waiting.SignInUrl, waiting.NeedsCode, waiting.IsSignedIn));

        ProviderState partial = await Take(ProviderAction.SendCode, ProviderKind.Claude, "half");
        Assert.Equal(("That doesn't look like the full code.", true), (partial.Problem, partial.NeedsCode));

        ProviderState done = await Take(ProviderAction.SendCode, ProviderKind.Claude, " good#code ");
        Assert.Equal((true, "a@example.test (max)", null, null), (done.IsSignedIn, done.Account, done.SignInUrl, done.Problem));

        Assert.False((await Take(ProviderAction.SignOut, ProviderKind.Claude)).IsSignedIn);
    }

    [Fact]
    public async Task ARefusedCodeEndsTheSignInAndSaysWhy()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await Take(ProviderAction.SignIn, ProviderKind.Claude);
        ProviderState refused = await Take(ProviderAction.SendCode, ProviderKind.Claude, "used#code");

        Assert.Equal(("That code wasn't accepted.", null, false), (refused.Problem, refused.SignInUrl, refused.IsSignedIn));
        Assert.Equal("That sign-in has ended. Start it again.", (await Take(ProviderAction.SendCode, ProviderKind.Claude, "good#code")).Problem);
        await Assert.ThrowsAsync<WorkerException>(() => Take(ProviderAction.SendCode, ProviderKind.Claude, "two\nlines"));
    }

    [Fact]
    public async Task CodexIsSignedInOnceItsCodeIsEnteredOnItsPage()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        ProviderState waiting = await Take(ProviderAction.SignIn, ProviderKind.Codex);
        Assert.Equal(("https://example.test/device", "AB12-CD345", false), (waiting.SignInUrl, waiting.SignInCode, waiting.NeedsCode));

        await File.WriteAllTextAsync(Path.Combine(folder, "codex.approved"), string.Empty);
        ProviderState state = waiting;
        // The tool can say it is signed in a moment before the sign-in that shows the page has exited.
        for (int attempt = 0; attempt < 100 && (!state.IsSignedIn || state.SignInUrl is not null); attempt++)
        {
            await Task.Delay(100);
            state = await Take(ProviderAction.Check, ProviderKind.Codex);
        }

        Assert.Equal((true, "Logged in using ChatGPT", null), (state.IsSignedIn, state.Account, state.SignInUrl));
    }

    [Fact]
    public async Task AFailedInstallSaysWhy()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.Delete(Path.Combine(folder, "codex"));
        TaskCompletionSource<CliResult> install = new();
        cli.Setup(item => item.Run("bash", It.Is<IReadOnlyList<string>>(arguments => arguments[1].Contains("chatgpt.com/codex/install.sh")), It.IsAny<TimeSpan>(), It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()))
            .Returns(install.Task);

        ProviderState installing = await Take(ProviderAction.Install, ProviderKind.Codex);
        Assert.Equal((true, false), (installing.IsInstalling, installing.IsInstalled));

        install.SetResult(new() { Success = false, Output = "curl: no such host\n" });
        ProviderState failed = await Take(ProviderAction.Check, ProviderKind.Codex);
        for (int attempt = 0; attempt < 100 && failed.IsInstalling; attempt++)
        {
            await Task.Delay(100);
            failed = await Take(ProviderAction.Check, ProviderKind.Codex);
        }

        Assert.Equal((false, false, "The install failed. curl: no such host"), (failed.IsInstalling, failed.IsInstalled, failed.Problem));
    }

    [Fact]
    public async Task EachSignInIsKeptApartFromTheOthers()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await Tool("claude", """
            case "$*" in
              "auth status") if [ -f "$CLAUDE_CONFIG_DIR/in" ]; then echo '{"loggedIn":true}'; else echo '{"loggedIn":false}'; exit 1; fi;;
              "auth login --claudeai")
                echo "https://example.test/authorize "; printf 'Paste code here if prompted > '
                read -r code; touch "$CLAUDE_CONFIG_DIR/in"; echo "Login successful.";;
            esac
            """);

        await Take(ProviderAction.SignIn, ProviderKind.Claude, signIn: "one");
        Assert.True((await Take(ProviderAction.SendCode, ProviderKind.Claude, "good#code", "one")).IsSignedIn);
        Assert.False((await Take(ProviderAction.Check, ProviderKind.Claude, signIn: "two")).IsSignedIn);
        Assert.True(File.Exists(Path.Combine(folder, "sign-ins", "one", "claude", "in")));

        await Take(ProviderAction.Forget, ProviderKind.Claude, signIn: "one");
        Assert.False(Directory.Exists(Path.Combine(folder, "sign-ins", "one")));
        await Assert.ThrowsAsync<WorkerException>(() => Take(ProviderAction.Forget, ProviderKind.Claude));
        await Assert.ThrowsAsync<WorkerException>(() => Take(ProviderAction.Check, ProviderKind.Claude, signIn: "../elsewhere"));
    }

    private async Task<ProviderState> Take(ProviderAction action, ProviderKind provider, string? code = null, string? signIn = null)
        => (await accounts.Run(new() { Action = action, Provider = provider, Code = code, SignIn = signIn })).Providers.Single(state => state.Provider == provider);

    private async Task Tool(string name, string script)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string tool = Path.Combine(folder, name);
        await File.WriteAllTextAsync(tool, $"#!/bin/sh\n{script}\n");
        File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
