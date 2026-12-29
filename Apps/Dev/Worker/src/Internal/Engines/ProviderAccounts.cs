namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Installing the providers' tools where the worker runs and signing in subscriptions, without a terminal.
/// </summary>
internal interface IProviderAccounts : IAsyncDisposable
{
    /// <summary>Does a step, and says how the providers are after it.</summary>
    /// <param name="request">The step.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The providers.</returns>
    /// <exception cref="WorkerException">The step cannot be taken.</exception>
    Task<ProviderList> Run(RunProviderAction request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="cli">The tools.</param>
/// <param name="folders">Where each sign-in is kept.</param>
internal sealed class ProviderAccounts(IProviderCli cli, ISignInFolders folders) : IProviderAccounts
{
    private readonly ProviderKind[] providers = [ProviderKind.Claude, ProviderKind.Codex];

    private readonly TimeSpan statusLimit = TimeSpan.FromSeconds(20);

    private readonly TimeSpan startLimit = TimeSpan.FromSeconds(30);

    private readonly TimeSpan answerLimit = TimeSpan.FromSeconds(45);

    private readonly TimeSpan quiet = TimeSpan.FromSeconds(3);

    private readonly TimeSpan installLimit = TimeSpan.FromMinutes(10);

    private readonly Regex link = new(@"https://\S+(?=\s)");

    private readonly Regex oneTimeCode = new(@"\b[A-Z0-9]{4}-[A-Z0-9]{4,6}\b");

    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly CancellationTokenSource stopped = new();

    private readonly ConcurrentDictionary<ProviderKind, Task> installs = new();

    private readonly ConcurrentDictionary<(ProviderKind Provider, string? SignIn), ISignInProcess> signIns = new();

    private readonly ConcurrentDictionary<(ProviderKind Provider, string? SignIn), string> problems = new();

    /// <inheritdoc />
    public async Task<ProviderList> Run(RunProviderAction request, CancellationToken cancellation = default)
    {
        if (request.Action != ProviderAction.Check)
        {
            // Local models are only installed: there is nothing to sign in to.
            if (request.Action != ProviderAction.Forget && !providers.Contains(request.Provider) && (request.Provider, request.Action) != (ProviderKind.Local, ProviderAction.Install))
            {
                throw new WorkerException("That provider has no sign-in.");
            }

            await gate.WaitAsync(cancellation);
            try
            {
                problems.TryRemove((request.Provider, request.SignIn), out _);
                await Take(request, cancellation);
            }
            finally
            {
                gate.Release();
            }
        }

        string? signIn = request.Action == ProviderAction.Forget ? null : request.SignIn;
        ProviderState[] states = await Task.WhenAll(providers.Select(provider => State(provider, signIn, cancellation)));
        return new ProviderList { Providers = [.. states, LocalState()] };
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stopped.CancelAsync();
        await Task.WhenAll(installs.Values).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        foreach (ISignInProcess signIn in signIns.Values)
        {
            signIn.Dispose();
        }

        signIns.Clear();
    }

    private string Name(ProviderKind provider)
        => provider switch
        {
            ProviderKind.Claude => "claude",
            ProviderKind.Codex => "codex",
            _ => "opencode",
        };

    private async Task Take(RunProviderAction request, CancellationToken cancellation)
    {
        ProviderKind provider = request.Provider;
        switch (request.Action)
        {
            case ProviderAction.Install:
                if (!installs.TryGetValue(provider, out Task? install) || install.IsCompleted)
                {
                    installs[provider] = Install(provider);
                }

                break;
            case ProviderAction.SignIn:
                await SignIn(provider, request.SignIn, cancellation);
                break;
            case ProviderAction.SendCode:
                await SendCode((provider, request.SignIn), request.Code?.Trim() ?? string.Empty, cancellation);
                break;
            case ProviderAction.Cancel:
                Drop((provider, request.SignIn));
                break;
            case ProviderAction.SignOut:
                Drop((provider, request.SignIn));
                await SignOut(provider, request.SignIn, cancellation);
                break;
            case ProviderAction.Forget:
                await Forget(request.SignIn ?? throw new WorkerException("The machine's own sign-in is not removed."), cancellation);
                break;
            default:
                throw new WorkerException("That is not a step.");
        }
    }

    private async Task Forget(string signIn, CancellationToken cancellation)
    {
        foreach (ProviderKind provider in providers)
        {
            Drop((provider, signIn));
            problems.TryRemove((provider, signIn), out _);
            await SignOut(provider, signIn, cancellation);
            problems.TryRemove((provider, signIn), out _);
        }

        folders.Delete(signIn);
    }

    // The providers' own installers, which put the tools in the home folder and need no other rights.
    private async Task Install(ProviderKind provider)
    {
        string script = provider switch
        {
            ProviderKind.Claude => "set -o pipefail; curl -fsSL https://claude.ai/install.sh | bash",
            ProviderKind.Codex => "set -o pipefail; curl -fsSL https://chatgpt.com/codex/install.sh | CODEX_NON_INTERACTIVE=1 sh",
            _ => "set -o pipefail; curl -fsSL https://opencode.ai/install | bash",
        };
        try
        {
            CliResult result = await cli.Run("bash", ["-c", script], installLimit, cancellation: stopped.Token);
            if (!result.Success)
            {
                problems[(provider, null)] = $"The install failed. {LastLine(result.Output)}".Trim();
            }
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            problems[(provider, null)] = $"The install failed. {exception.Message}";
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task SignIn(ProviderKind provider, string? account, CancellationToken cancellation)
    {
        (ProviderKind, string?) key = (provider, account);
        Drop(key);
        ISignInProcess signIn;
        try
        {
            signIn = new SignInProcess(cli.Find(Name(provider)), provider == ProviderKind.Claude ? ["auth", "login", "--claudeai"] : ["login", "--device-auth"], folders.Variables(account));
        }
        catch (Win32Exception)
        {
            problems[key] = $"{provider} is not installed.";
            return;
        }

        bool IsAsking()
            => link.IsMatch(signIn.Output) && (provider == ProviderKind.Claude || oneTimeCode.IsMatch(signIn.Output));

        DateTimeOffset until = DateTimeOffset.UtcNow + startLimit;
        while (!IsAsking() && !signIn.HasEnded && DateTimeOffset.UtcNow < until)
        {
            await Task.Delay(100, cancellation);
        }

        if (IsAsking() && !signIn.HasEnded)
        {
            signIns[key] = signIn;
            return;
        }

        problems[key] = $"The sign-in did not start. {LastLine(signIn.Output)}".Trim();
        signIn.Dispose();
    }

    private async Task SendCode((ProviderKind Provider, string? SignIn) key, string code, CancellationToken cancellation)
    {
        if (code.Length is 0 or > 2000 || code.Any(char.IsControl))
        {
            throw new WorkerException("That is not a code.");
        }

        if (!signIns.TryGetValue(key, out ISignInProcess? signIn) || signIn.HasEnded)
        {
            Drop(key);
            problems[key] = "That sign-in has ended. Start it again.";
            return;
        }

        int from = signIn.Output.Length;
        await signIn.Send(code, cancellation);

        // The command ends on success and on a refused code, but waits for another when one is not whole.
        DateTimeOffset until = DateTimeOffset.UtcNow + answerLimit;
        (int length, DateTimeOffset changed) = (from, DateTimeOffset.UtcNow);
        while (!signIn.HasEnded && DateTimeOffset.UtcNow < until)
        {
            string output = signIn.Output;
            if (output.Length != length)
            {
                (length, changed) = (output.Length, DateTimeOffset.UtcNow);
            }
            else if (length > from && DateTimeOffset.UtcNow - changed > quiet && !output[from..].Contains("successful", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            await Task.Delay(100, cancellation);
        }

        if (!signIn.HasEnded)
        {
            string said = LastLine(signIn.Output[from..]);
            problems[key] = said.Length > 0 ? said : "The code was not answered.";
        }
        else
        {
            Settle(key, signIn);
        }
    }

    private async Task SignOut(ProviderKind provider, string? signIn, CancellationToken cancellation)
    {
        try
        {
            CliResult result = await cli.Run(cli.Find(Name(provider)), provider == ProviderKind.Claude ? ["auth", "logout"] : ["logout"], statusLimit, folders.Variables(signIn), cancellation);
            if (!result.Success)
            {
                problems[(provider, signIn)] = $"The sign-out failed. {LastLine(result.Output)}".Trim();
            }
        }
        catch (Win32Exception)
        {
            problems[(provider, signIn)] = $"{provider} is not installed.";
        }
    }

    private void Drop((ProviderKind Provider, string? SignIn) key)
    {
        if (signIns.TryRemove(key, out ISignInProcess? signIn))
        {
            signIn.Dispose();
        }
    }

    // Keeps why an ended sign-in failed, and lets go of it.
    private void Settle((ProviderKind Provider, string? SignIn) key, ISignInProcess signIn)
    {
        string? failure = signIn.Succeeded ? null : LastLine(signIn.Output);
        if (signIns.TryRemove(new KeyValuePair<(ProviderKind, string?), ISignInProcess>(key, signIn)))
        {
            if (failure is not null)
            {
                problems[key] = failure.Length > 0 ? failure : "The sign-in ended.";
            }

            signIn.Dispose();
        }
    }

    private ProviderState LocalState()
    {
        bool isInstalling = installs.TryGetValue(ProviderKind.Local, out Task? install) && !install.IsCompleted;
        return new ProviderState
        {
            Provider = ProviderKind.Local,
            IsInstalled = !isInstalling && File.Exists(cli.Find(Name(ProviderKind.Local))),
            IsInstalling = isInstalling,
            Problem = problems.GetValueOrDefault((ProviderKind.Local, null)),
        };
    }

    private async Task<ProviderState> State(ProviderKind provider, string? account, CancellationToken cancellation)
    {
        (ProviderKind, string?) key = (provider, account);
        if (signIns.TryGetValue(key, out ISignInProcess? signIn) && signIn.HasEnded)
        {
            Settle(key, signIn);
            signIn = null;
        }

        bool isInstalling = installs.TryGetValue(provider, out Task? install) && !install.IsCompleted;
        string command = cli.Find(Name(provider));
        bool isInstalled = !isInstalling && File.Exists(command);
        (bool isSignedIn, string? name) = isInstalled ? await Account(provider, command, account, cancellation) : (false, null);
        string? output = signIn?.Output;
        return new ProviderState
        {
            Provider = provider,
            IsInstalled = isInstalled,
            IsInstalling = isInstalling,
            IsSignedIn = isSignedIn,
            Account = name,
            SignInUrl = output is null ? null : link.Match(output).Value,
            SignInCode = output is null || provider != ProviderKind.Codex ? null : oneTimeCode.Match(output).Value,
            NeedsCode = signIn is not null && provider == ProviderKind.Claude,
            Problem = problems.GetValueOrDefault(key) ?? problems.GetValueOrDefault((provider, null)),
        };
    }

    private async Task<(bool IsSignedIn, string? Account)> Account(ProviderKind provider, string command, string? signIn, CancellationToken cancellation)
    {
        CliResult result;
        try
        {
            result = await cli.Run(command, provider == ProviderKind.Claude ? ["auth", "status"] : ["login", "status"], statusLimit, folders.Variables(signIn), cancellation);
        }
        catch (Win32Exception)
        {
            return (false, null);
        }

        if (!result.Success)
        {
            return (false, null);
        }

        if (provider == ProviderKind.Codex)
        {
            return (true, result.Output.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("Logged in", StringComparison.Ordinal)));
        }

        try
        {
            int start = result.Output.IndexOf('{');
            using JsonDocument status = JsonDocument.Parse(result.Output[start..(result.Output.LastIndexOf('}') + 1)]);
            string? email = status.RootElement.TryGetProperty("email", out JsonElement found) ? found.GetString() : null;
            string? plan = status.RootElement.TryGetProperty("subscriptionType", out JsonElement kind) ? kind.GetString() : null;
            return (true, email is null ? plan : plan is null ? email : $"{email} ({plan})");
        }
        catch (Exception exception) when (exception is JsonException or ArgumentOutOfRangeException or InvalidOperationException)
        {
            return (true, null);
        }
    }

    // What a command said last, without the prompt Claude leaves in front of it.
    private string LastLine(string output)
        => output.Replace("Paste code here if prompted >", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault() ?? string.Empty;
}
