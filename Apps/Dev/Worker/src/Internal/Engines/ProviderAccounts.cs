namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Installing the providers' tools where the worker runs and signing in subscriptions, without a terminal.
/// </summary>
internal interface IProviderAccounts : IAsyncDisposable
{
    /// <summary>Does a step, and says how the provider is after it.</summary>
    /// <param name="request">The step.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The provider.</returns>
    /// <exception cref="WorkerException">The step cannot be taken.</exception>
    Task<ProviderState> Run(RunProviderAction request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="prompters">Live AI.</param>
internal sealed class ProviderAccounts(IPrompters prompters) : IProviderAccounts
{
    private readonly ProviderKind[] providers = [ProviderKind.Claude, ProviderKind.Codex, ProviderKind.Copilot];

    private readonly TimeSpan answerLimit = TimeSpan.FromSeconds(45);

    private readonly TimeSpan installLimit = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly CancellationTokenSource stopped = new();

    private readonly ConcurrentDictionary<ProviderKind, Task> installs = new();

    private readonly ConcurrentDictionary<(ProviderKind Provider, string? SignIn), IPromptSignIn> signIns = new();

    private readonly ConcurrentDictionary<(ProviderKind Provider, string? SignIn), string> problems = new();

    /// <inheritdoc />
    public async Task<ProviderState> Run(RunProviderAction request, CancellationToken cancellation = default)
    {
        if (request.Action != ProviderAction.Check)
        {
            // Local models are only installed: there is nothing to sign in to.
            if (request.Action is not (ProviderAction.Forget or ProviderAction.Install) && !providers.Contains(request.Provider))
            {
                throw new WorkerException("That provider has no login.");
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

        return request.Action == ProviderAction.Forget ? new() { Provider = request.Provider } : await State(request.Provider, request.SignIn, cancellation);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stopped.CancelAsync();
        await Task.WhenAll(installs.Values).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        foreach ((ProviderKind, string?) key in signIns.Keys)
        {
            await Drop(key);
        }
    }

    private async Task Take(RunProviderAction request, CancellationToken cancellation)
    {
        (ProviderKind Provider, string? SignIn) key = (request.Provider, request.SignIn);
        switch (request.Action)
        {
            case ProviderAction.Install:
                if (!installs.TryGetValue(request.Provider, out Task? install) || install.IsCompleted)
                {
                    problems.TryRemove((request.Provider, null), out _);
                    installs[request.Provider] = Install(request.Provider);
                }

                break;
            case ProviderAction.SignIn:
                await Drop(key);
                await Try(key, "The login did not start.", async () => signIns[key] = await prompters.For().Accounts.SignIn(Setup(key), request.SignIn is null, cancellation: cancellation));
                break;
            case ProviderAction.SendCode:
                await SendCode(key, request.Code?.Trim() ?? "", cancellation);
                break;
            case ProviderAction.Cancel:
                await Drop(key);
                break;
            case ProviderAction.SignOut:
                await Drop(key);
                await Try(key, "The logout failed.", () => prompters.For().Accounts.SignOut(Setup(key), request.SignIn is null, cancellation));
                break;
            case ProviderAction.Forget:
                await Forget(request.SignIn ?? throw new WorkerException("The machine's own login is not removed."), cancellation);
                break;
            default:
                throw new WorkerException("That is not a step.");
        }
    }

    private async Task Forget(string signIn, CancellationToken cancellation)
    {
        string folder = prompters.Folder(signIn);
        foreach (ProviderKind provider in providers)
        {
            await Drop((provider, signIn));
            problems.TryRemove((provider, signIn), out _);
        }

        if (!Directory.Exists(folder))
        {
            return;
        }

        IPrompter prompter = prompters.For();

        // Live AI needs the account to delete what its tool keeps of a conversation.
        foreach (PromptSessionInfo session in (await prompter.List(cancellation)).Where(session => session.Labels.GetValueOrDefault(LiveAiEngine.SignInLabel) == signIn))
        {
            try
            {
                await prompter.Delete(session.Id, cancellation);
            }
            catch (PromptException)
            {
                // One its tool no longer has does not keep the login.
            }
        }

        foreach (PromptSetup setup in providers.Select(provider => Setup((provider, signIn))))
        {
            try
            {
                await prompter.Accounts.Forget(setup, cancellation);
            }
            catch (PromptException)
            {
                // Live AI deletes only folders it made, so one from before it is signed out here and goes with the rest.
                await SignOut(prompter, setup, cancellation);
            }
        }

        Directory.Delete(folder, true);
    }

    // Without its tool a sign-in still goes with its folder.
    private async Task SignOut(IPrompter prompter, PromptSetup setup, CancellationToken cancellation)
    {
        try
        {
            await prompter.Accounts.SignOut(setup, cancellation: cancellation);
        }
        catch (PromptException)
        {
        }
    }

    private async Task Install(ProviderKind provider)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token);
        limit.CancelAfter(installLimit);
        try
        {
            await prompters.Use(provider, await prompters.For().Tools.Install(prompters.Named(provider), cancellation: limit.Token), stopped.Token);
        }
        catch (Exception exception) when (exception is PromptException or IOException or UnauthorizedAccessException)
        {
            problems[(provider, null)] = $"The install failed. {exception.Message}";
        }
        catch (OperationCanceledException) when (!stopped.IsCancellationRequested)
        {
            problems[(provider, null)] = "The install failed. It took too long.";
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task SendCode((ProviderKind Provider, string? SignIn) key, string code, CancellationToken cancellation)
    {
        if (code.Length is 0 or > 2000 || code.Any(char.IsControl))
        {
            throw new WorkerException("That is not a code.");
        }

        await Settle(key);
        if (!signIns.TryGetValue(key, out IPromptSignIn? signIn))
        {
            problems.TryAdd(key, "That login has ended. Start it again.");
            return;
        }

        await Try(key, "The login failed.", async () =>
        {
            await signIn.Enter(code, cancellation);
            await Task.WhenAny(signIn.Completion, Task.Delay(answerLimit, cancellation));
            cancellation.ThrowIfCancellationRequested();
        });
    }

    private async Task Drop((ProviderKind Provider, string? SignIn) key)
    {
        if (signIns.TryRemove(key, out IPromptSignIn? signIn))
        {
            await signIn.DisposeAsync();
        }
    }

    // Keeps why an ended sign-in failed, and lets go of it.
    private async Task Settle((ProviderKind Provider, string? SignIn) key)
    {
        if (!signIns.TryGetValue(key, out IPromptSignIn? signIn) || !signIn.Completion.IsCompleted || !signIns.TryRemove(new(key, signIn)))
        {
            return;
        }

        if (signIn.Completion.IsFaulted)
        {
            problems[key] = signIn.Completion.Exception.InnerException?.Message ?? "The login failed.";
        }

        await signIn.DisposeAsync();
    }

    private async Task Try((ProviderKind Provider, string? SignIn) key, string failure, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (PromptException exception)
        {
            problems[key] = $"{failure} {exception.Message}";
        }
    }

    // Live AI takes no setup for local models without a model, though only the tool is asked about.
    private PromptSetup Setup((ProviderKind Provider, string? SignIn) key)
        => prompters.Setup(new() { EngineId = "account", Provider = key.Provider, SignIn = key.SignIn, Model = key.Provider == ProviderKind.Local ? "any" : "" });

    private async Task<ProviderState> State(ProviderKind provider, string? account, CancellationToken cancellation)
    {
        (ProviderKind, string?) key = (provider, account);
        await Settle(key);
        IPromptSignIn? signIn = signIns.GetValueOrDefault(key);
        ProviderState state = new()
        {
            Provider = provider,
            SignInUrl = signIn?.Address.OriginalString,
            SignInCode = signIn?.Code,
            NeedsCode = signIn?.NeedsCode ?? false,
            Problem = problems.GetValueOrDefault(key) ?? problems.GetValueOrDefault((provider, null)),
        };
        if (installs.TryGetValue(provider, out Task? install) && !install.IsCompleted)
        {
            return state with { IsInstalling = true };
        }

        PromptToolStatus status = await prompters.For().GetStatus(Setup(key), cancellation);
        bool isOutdated = status is { IsInstalled: true, Failure.Kind: PromptFailureKind.ToolMissing };
        return state with
        {
            IsInstalled = status.IsInstalled,
            Version = status.Version?.ToString(),
            IsOutdated = isOutdated,
            IsSignedIn = status.IsSignedIn == true,
            IsUnknown = status is { IsInstalled: true, IsSignedIn: null } && providers.Contains(provider),
            Account = status.Account is { Name: { } name, Plan: { } plan } ? $"{name} ({plan})" : status.Account?.Name ?? status.Account?.Plan,
            Problem = state.Problem
                ?? (isOutdated ? $"{provider} {status.Version} is too old. Update it to {status.LowestVersion} or newer." : status.IsInstalled ? status.Failure?.Message : null),
        };
    }
}
