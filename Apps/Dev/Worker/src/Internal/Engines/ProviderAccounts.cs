namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Installing Claude and Codex where the worker runs and signing in their subscriptions, without a terminal.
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
internal sealed class ProviderAccounts(IProviderCli cli) : IProviderAccounts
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

    private readonly ConcurrentDictionary<ProviderKind, ISignInProcess> signIns = new();

    private readonly ConcurrentDictionary<ProviderKind, string> problems = new();

    /// <inheritdoc />
    public async Task<ProviderList> Run(RunProviderAction request, CancellationToken cancellation = default)
    {
        if (request.Action != ProviderAction.Check)
        {
            if (!providers.Contains(request.Provider))
            {
                throw new WorkerException("That provider has no sign-in.");
            }

            await gate.WaitAsync(cancellation);
            try
            {
                problems.TryRemove(request.Provider, out _);
                await Take(request, cancellation);
            }
            finally
            {
                gate.Release();
            }
        }

        return new ProviderList { Providers = await Task.WhenAll(providers.Select(provider => State(provider, cancellation))) };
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
        => provider == ProviderKind.Claude ? "claude" : "codex";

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
                await SignIn(provider, cancellation);
                break;
            case ProviderAction.SendCode:
                await SendCode(provider, request.Code?.Trim() ?? string.Empty, cancellation);
                break;
            case ProviderAction.Cancel:
                Drop(provider);
                break;
            case ProviderAction.SignOut:
                Drop(provider);
                await SignOut(provider, cancellation);
                break;
            default:
                throw new WorkerException("That is not a step.");
        }
    }

    // The providers' own installers, which put the tools in the home folder and need no other rights.
    private async Task Install(ProviderKind provider)
    {
        string script = provider == ProviderKind.Claude
            ? "set -o pipefail; curl -fsSL https://claude.ai/install.sh | bash"
            : "set -o pipefail; curl -fsSL https://chatgpt.com/codex/install.sh | CODEX_NON_INTERACTIVE=1 sh";
        try
        {
            CliResult result = await cli.Run("bash", ["-c", script], installLimit, stopped.Token);
            if (!result.Success)
            {
                problems[provider] = $"The install failed. {LastLine(result.Output)}".Trim();
            }
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            problems[provider] = $"The install failed. {exception.Message}";
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task SignIn(ProviderKind provider, CancellationToken cancellation)
    {
        Drop(provider);
        ISignInProcess signIn;
        try
        {
            signIn = new SignInProcess(cli.Find(Name(provider)), provider == ProviderKind.Claude ? ["auth", "login", "--claudeai"] : ["login", "--device-auth"]);
        }
        catch (Win32Exception)
        {
            problems[provider] = $"{provider} is not installed.";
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
            signIns[provider] = signIn;
            return;
        }

        problems[provider] = $"The sign-in did not start. {LastLine(signIn.Output)}".Trim();
        signIn.Dispose();
    }

    private async Task SendCode(ProviderKind provider, string code, CancellationToken cancellation)
    {
        if (code.Length is 0 or > 2000 || code.Any(char.IsControl))
        {
            throw new WorkerException("That is not a code.");
        }

        if (!signIns.TryGetValue(provider, out ISignInProcess? signIn) || signIn.HasEnded)
        {
            Drop(provider);
            problems[provider] = "That sign-in has ended. Start it again.";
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
            problems[provider] = said.Length > 0 ? said : "The code was not answered.";
        }
        else
        {
            Settle(provider, signIn);
        }
    }

    private async Task SignOut(ProviderKind provider, CancellationToken cancellation)
    {
        try
        {
            CliResult result = await cli.Run(cli.Find(Name(provider)), provider == ProviderKind.Claude ? ["auth", "logout"] : ["logout"], statusLimit, cancellation);
            if (!result.Success)
            {
                problems[provider] = $"The sign-out failed. {LastLine(result.Output)}".Trim();
            }
        }
        catch (Win32Exception)
        {
            problems[provider] = $"{provider} is not installed.";
        }
    }

    private void Drop(ProviderKind provider)
    {
        if (signIns.TryRemove(provider, out ISignInProcess? signIn))
        {
            signIn.Dispose();
        }
    }

    // Keeps why an ended sign-in failed, and lets go of it.
    private void Settle(ProviderKind provider, ISignInProcess signIn)
    {
        string? failure = signIn.Succeeded ? null : LastLine(signIn.Output);
        if (signIns.TryRemove(new KeyValuePair<ProviderKind, ISignInProcess>(provider, signIn)))
        {
            if (failure is not null)
            {
                problems[provider] = failure.Length > 0 ? failure : "The sign-in ended.";
            }

            signIn.Dispose();
        }
    }

    private async Task<ProviderState> State(ProviderKind provider, CancellationToken cancellation)
    {
        if (signIns.TryGetValue(provider, out ISignInProcess? signIn) && signIn.HasEnded)
        {
            Settle(provider, signIn);
            signIn = null;
        }

        bool isInstalling = installs.TryGetValue(provider, out Task? install) && !install.IsCompleted;
        string command = cli.Find(Name(provider));
        bool isInstalled = !isInstalling && File.Exists(command);
        (bool isSignedIn, string? account) = isInstalled ? await Account(provider, command, cancellation) : (false, null);
        string? output = signIn?.Output;
        return new ProviderState
        {
            Provider = provider,
            IsInstalled = isInstalled,
            IsInstalling = isInstalling,
            IsSignedIn = isSignedIn,
            Account = account,
            SignInUrl = output is null ? null : link.Match(output).Value,
            SignInCode = output is null || provider != ProviderKind.Codex ? null : oneTimeCode.Match(output).Value,
            NeedsCode = signIn is not null && provider == ProviderKind.Claude,
            Problem = problems.GetValueOrDefault(provider),
        };
    }

    private async Task<(bool IsSignedIn, string? Account)> Account(ProviderKind provider, string command, CancellationToken cancellation)
    {
        CliResult result;
        try
        {
            result = await cli.Run(command, provider == ProviderKind.Claude ? ["auth", "status"] : ["login", "status"], statusLimit, cancellation);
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
