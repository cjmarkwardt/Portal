namespace Markwardt.Portal.Dev.Runner;

/// <summary>What Dev asks of the engines of a registration: keys, sign-ins, models, usage, tools, answers and images.</summary>
internal interface IEngineDesk
{
    /// <summary>Answers a question and sends the answer.</summary>
    /// <param name="registrationId">The registration asked.</param>
    /// <param name="client">Sends as that registration.</param>
    /// <param name="query">The question.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once answered.</returns>
    Task Answer(string registrationId, IDevClient client, RunnerQuery query, CancellationToken cancellation = default);

    /// <summary>Forgets an engine that was removed, and a sign-in no engine uses any more.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="control">What to forget.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once forgotten.</returns>
    Task Forget(string registrationId, RunnerJob control, CancellationToken cancellation = default);

    /// <summary>Forgets everything kept for a registration that is gone.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once forgotten.</returns>
    Task ForgetAll(string registrationId, CancellationToken cancellation = default);

    /// <summary>The engines that cannot work for want of a sign-in or a key.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="engines">The registration's engines, as Dev has them.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Their identifiers.</returns>
    Task<IReadOnlyList<string>> Unready(string registrationId, IReadOnlyList<RunnerAccount> engines, CancellationToken cancellation = default);

    /// <summary>Installs the tool of a provider, unless it is there.</summary>
    /// <param name="control">The job naming the provider.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once the install is under way.</returns>
    Task Install(RunnerJob control, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="worker">The local worker.</param>
/// <param name="accounts">The keys and sign-ins.</param>
/// <param name="log">Says what goes wrong.</param>
internal sealed class EngineDesk(ILocalWorker worker, IAccountStore accounts, TextWriter log) : IEngineDesk
{
    // Asking a provider's tool whether it is signed in takes a moment, and every poll would ask.
    private readonly TimeSpan checkedFor = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, (bool IsSignedIn, DateTimeOffset At)> signIns = new();

    /// <inheritdoc />
    public async Task Answer(string registrationId, IDevClient client, RunnerQuery query, CancellationToken cancellation = default)
    {
        ReportAnswer answer;
        try
        {
            answer = OperatingSystem.IsWindows()
                ? new() { QueryId = query.Id, Problem = "Text engines run on Linux only." }
                : await Ask(registrationId, query, cancellation);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or JsonException or System.ComponentModel.Win32Exception)
        {
            answer = new() { QueryId = query.Id, Problem = exception.Message };
        }

        try
        {
            await client.Send(answer, cancellation);
        }
        catch (HttpRequestException exception)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} {exception.Message}");
        }
    }

    /// <inheritdoc />
    public async Task Forget(string registrationId, RunnerJob control, CancellationToken cancellation = default)
    {
        if (control.EngineId is { } engine)
        {
            await accounts.Remove(registrationId, engine, cancellation);
        }

        // Dev names a sign-in only once no engine of the registration uses it.
        if (control.SignInId is { } signIn)
        {
            await worker.Send(new RunProviderAction { Action = ProviderAction.Forget, SignIn = signIn }, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task ForgetAll(string registrationId, CancellationToken cancellation = default)
    {
        foreach (string signIn in await accounts.Delete(registrationId, cancellation))
        {
            await worker.Send(new RunProviderAction { Action = ProviderAction.Forget, SignIn = signIn }, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Unready(string registrationId, IReadOnlyList<RunnerAccount> engines, CancellationToken cancellation = default)
    {
        List<string> unready = [];
        foreach (RunnerAccount engine in engines)
        {
            if (engine.UsesKey)
            {
                if (string.IsNullOrEmpty((await accounts.Find(registrationId, engine.Id, cancellation)).ApiKey))
                {
                    unready.Add(engine.Id);
                }
            }
            else if (engine is { Provider: ProviderKind.Claude or ProviderKind.Codex, SignInId: { } signIn } && !OperatingSystem.IsWindows()
                && !await IsSignedIn(engine.Provider.Value, signIn, cancellation))
            {
                unready.Add(engine.Id);
            }
        }

        return unready;
    }

    /// <inheritdoc />
    public async Task Install(RunnerJob control, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows() || !Enum.TryParse(control.Provider, true, out ProviderKind provider))
        {
            return;
        }

        ProviderList list = await worker.Send(new RunProviderAction { Provider = provider }, cancellation);
        if (!list.Providers.Any(state => state.Provider == provider && (state.IsInstalled || state.IsInstalling)))
        {
            await worker.Send(new RunProviderAction { Action = ProviderAction.Install, Provider = provider }, cancellation);
        }
    }

    private async Task<bool> IsSignedIn(ProviderKind provider, string signIn, CancellationToken cancellation)
    {
        if (signIns.TryGetValue(signIn, out (bool IsSignedIn, DateTimeOffset At) known) && DateTimeOffset.UtcNow - known.At < checkedFor)
        {
            return known.IsSignedIn;
        }

        try
        {
            ProviderList list = await worker.Send(new RunProviderAction { Provider = provider, SignIn = signIn }, cancellation);
            bool isSignedIn = list.Providers.Any(state => state.Provider == provider && state.IsSignedIn);
            signIns[signIn] = (isSignedIn, DateTimeOffset.UtcNow);
            return isSignedIn;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            // What cannot be checked is left to be found out by the work.
            log.WriteLine($"{DateTimeOffset.Now:u} A sign-in could not be checked. {exception.Message}");
            return true;
        }
    }

    private async Task<ReportAnswer> Ask(string registrationId, RunnerQuery query, CancellationToken cancellation = default)
    {
        string? engine = query.EngineId;
        if (engine is not null && query.SignInId is { } signIn && query.Kind != RunnerQueryKind.Models)
        {
            await accounts.Change(registrationId, engine, secret => secret with { SignIn = signIn }, cancellation);
        }

        string? saved = engine is null ? null : (await accounts.Find(registrationId, engine, cancellation)).ApiKey;
        switch (query.Kind)
        {
            case RunnerQueryKind.Models:
                // No key given means the one kept; an empty one means the subscription.
                string? key = query.ApiKey is null ? saved : query.ApiKey.Length > 0 ? query.ApiKey : null;
                ModelList models = await worker.Send(new ListProviderModels { Provider = query.Provider, ApiKey = key, SignIn = query.SignInId, Server = query.Server, Place = query.Place }, cancellation);
                return new() { QueryId = query.Id, Models = models };
            case RunnerQueryKind.Account:
                // It may just have been signed in or out.
                signIns.Clear();
                ProviderList list = await worker.Send(new RunProviderAction { Action = query.Action, Provider = query.Provider, SignIn = query.SignInId, Code = query.Code }, cancellation);
                return new() { QueryId = query.Id, Account = list.Providers.First(state => state.Provider == query.Provider) };
            case RunnerQueryKind.Key when engine is not null:
                await accounts.Change(registrationId, engine, secret => secret with { ApiKey = string.IsNullOrEmpty(query.ApiKey) ? null : query.ApiKey }, cancellation);
                return new() { QueryId = query.Id };
            case RunnerQueryKind.Usage when engine is not null:
                EngineUsage usage = await worker.Send(new GetUsage { Engine = new() { EngineId = engine, Provider = query.Provider, SignIn = query.SignInId, ApiKey = saved } }, cancellation);
                return new() { QueryId = query.Id, Usage = usage.Windows };
            case RunnerQueryKind.Ask when engine is not null:
                EngineAnswer said = await worker.Send(
                    new AskEngine
                    {
                        Engine = new() { EngineId = engine, Provider = query.Provider, SignIn = query.SignInId, ApiKey = saved, Server = query.Server, Model = query.Model, Effort = query.Effort },
                        Prompt = query.Prompt ?? string.Empty,
                        Instructions = query.Instructions ?? string.Empty,
                        AllowsWeb = query.AllowsWeb,
                    },
                    cancellation);
                return new() { QueryId = query.Id, Text = said.Text, Problem = said.Problem, Tokens = said.Tokens, Usage = said.Windows };
            case RunnerQueryKind.Image when query.Image is { } image:
                ImageAnswer made = await worker.Send(new GenerateImage { Image = image, ApiKey = saved }, cancellation);
                return new() { QueryId = query.Id, Images = made.Images, Problem = made.Problem };
            case RunnerQueryKind.ImageModels when query.Image is { } service:
                ModelList offered = await worker.Send(new ListImageServiceModels { IsLocal = service.IsLocal, Server = service.Server, ApiKey = query.ApiKey ?? saved }, cancellation);
                return new() { QueryId = query.Id, Models = offered };
            default:
                return new() { QueryId = query.Id, Problem = "The runner does not know that question. Update it." };
        }
    }
}
