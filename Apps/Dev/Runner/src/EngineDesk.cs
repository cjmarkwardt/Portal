namespace Markwardt.Portal.Dev.Runner;

/// <summary>What Dev asks of the engines of a registration: keys, sign-ins, models, usage, tools, answers and images.</summary>
internal interface IEngineDesk
{
    /// <summary>Answers a question and sends the answer.</summary>
    /// <param name="registrationId">The registration asked.</param>
    /// <param name="client">Sends as that registration.</param>
    /// <param name="query">The question.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether which engines can work may have changed.</returns>
    Task<bool> Answer(string registrationId, IDevClient client, RunnerQuery query, CancellationToken cancellation = default);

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

    /// <summary>Finds the engines that cannot work for want of a sign-in, a key or a tool.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="engines">The registration's engines, as Dev has them.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Which they are.</returns>
    Task<EngineReadiness> Check(string registrationId, IReadOnlyList<RunnerAccount> engines, CancellationToken cancellation = default);

    /// <summary>Has the next check ask the tools anew, such as after work that could not use one.</summary>
    void Doubt();

    /// <summary>Installs the tool of a provider, or updates one that is too old.</summary>
    /// <param name="control">The job naming the provider.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once the install is under way.</returns>
    Task Install(RunnerJob control, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="worker">The local worker.</param>
/// <param name="accounts">The keys and sign-ins.</param>
/// <param name="servers">The commands that start model servers.</param>
/// <param name="feed">Follows the worker.</param>
/// <param name="images">Makes images.</param>
/// <param name="log">Says what goes wrong.</param>
internal sealed class EngineDesk(ILocalWorker worker, IAccountStore accounts, IModelServers servers, IWorkerFeed feed, IImageRelay images, TextWriter log) : IEngineDesk
{
    // Asking a provider's tool whether it is signed in takes a moment, and every poll would ask.
    private readonly TimeSpan checkedFor = TimeSpan.FromMinutes(10);

    // A missing tool is likely being seen to.
    private readonly TimeSpan missedFor = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<(ProviderKind Provider, string? SignIn), (ProviderState State, DateTimeOffset Until)> states = new();

    /// <inheritdoc />
    public async Task<bool> Answer(string registrationId, IDevClient client, RunnerQuery query, CancellationToken cancellation = default)
    {
        ReportAnswer answer;
        try
        {
            answer = OperatingSystem.IsWindows()
                ? new() { QueryId = query.Id, Problem = "Text engines run on Linux only." }
                : await Ask(registrationId, client, query, cancellation);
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

        return query.Kind is RunnerQueryKind.Account or RunnerQueryKind.Key || answer.Problem is not null && states.IsEmpty;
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
        List<Exception> failures = [];
        foreach (string signIn in await accounts.Delete(registrationId, cancellation))
        {
            try
            {
                await worker.Send(new RunProviderAction { Action = ProviderAction.Forget, SignIn = signIn }, cancellation);
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count > 0)
        {
            throw new IOException(string.Join(' ', failures.Select(failure => failure.Message).Distinct()));
        }
    }

    /// <inheritdoc />
    public async Task<EngineReadiness> Check(string registrationId, IReadOnlyList<RunnerAccount> engines, CancellationToken cancellation = default)
    {
        List<string> unready = [];
        List<string> outdated = [];
        List<string> startable = [];
        foreach (RunnerAccount engine in engines)
        {
            bool isKeyed = !engine.UsesKey || !string.IsNullOrEmpty((await accounts.Find(registrationId, engine.Id, cancellation)).ApiKey);
            ProviderState? state = engine.Provider is { } provider && !OperatingSystem.IsWindows()
                ? await State(provider, engine.UsesKey ? null : engine.SignInId, cancellation)
                : null;
            bool needsTool = state?.NeedsTool == true;
            bool needsSignIn = engine is { UsesKey: false, SignInId: not null } && state is { IsSignedIn: false, IsUnknown: false };
            if (!isKeyed || needsTool || needsSignIn)
            {
                unready.Add(engine.Id);
            }

            if (needsTool)
            {
                outdated.Add(engine.Id);
            }

            if (engine.Provider == ProviderKind.Local && await servers.Find(engine.Server, cancellation) is not null)
            {
                startable.Add(engine.Id);
            }
        }

        return new() { Unready = unready, Outdated = outdated, Startable = startable };
    }

    /// <inheritdoc />
    public void Doubt()
        => states.Clear();

    /// <inheritdoc />
    public async Task Install(RunnerJob control, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows() || !Enum.TryParse(control.Provider, true, out ProviderKind provider))
        {
            return;
        }

        ProviderState state = await worker.Send(new RunProviderAction { Provider = provider }, cancellation);
        if (state.NeedsTool)
        {
            await worker.Send(new RunProviderAction { Action = ProviderAction.Install, Provider = provider }, cancellation);
            Doubt();
        }
    }

    private async Task<ProviderState?> State(ProviderKind provider, string? signIn, CancellationToken cancellation)
    {
        if (states.TryGetValue((provider, signIn), out (ProviderState State, DateTimeOffset Until) known) && DateTimeOffset.UtcNow < known.Until)
        {
            return known.State;
        }

        try
        {
            ProviderState state = await worker.Send(new RunProviderAction { Provider = provider, SignIn = signIn }, cancellation);
            states[(provider, signIn)] = (state, DateTimeOffset.UtcNow + (state is { IsInstalled: true, IsOutdated: false } ? checkedFor : missedFor));
            return state;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            // What cannot be checked is left to be found out by the work.
            log.WriteLine($"{DateTimeOffset.Now:u} A provider could not be checked. {exception.Message}");
            return null;
        }
    }

    private async Task<ReportAnswer> Ask(string registrationId, IDevClient client, RunnerQuery query, CancellationToken cancellation = default)
    {
        string? engine = query.EngineId;
        if (engine is not null && query.SignInId is { } signIn && query.Kind is not (RunnerQueryKind.Models or RunnerQueryKind.Connectors))
        {
            await accounts.Change(registrationId, engine, secret => secret with { SignIn = signIn }, cancellation);
        }

        string? saved = engine is null ? null : (await accounts.Find(registrationId, engine, cancellation)).ApiKey;
        string? start = query.Provider == ProviderKind.Local ? await servers.Find(query.Server, cancellation) : null;
        switch (query.Kind)
        {
            case RunnerQueryKind.Models:
                // No key given means the one kept; an empty one means the subscription.
                string? key = query.ApiKey is null ? saved : query.ApiKey.Length > 0 ? query.ApiKey : null;
                ModelList models = await worker.Send(new ListProviderModels { Provider = query.Provider, ApiKey = key, SignIn = query.SignInId, Address = query.Address, Server = query.Server, ServerCommand = start, Place = query.Place }, cancellation);
                return new() { QueryId = query.Id, Models = models };
            case RunnerQueryKind.Connectors:
                return new() { QueryId = query.Id, Connectors = await worker.Send(new ListConnectors { Provider = query.Provider, SignIn = query.SignInId, Place = query.Place }, cancellation) };
            case RunnerQueryKind.Account:
                // It may just have been signed in or out.
                Doubt();
                return new() { QueryId = query.Id, Account = await worker.Send(new RunProviderAction { Action = query.Action, Provider = query.Provider, SignIn = query.SignInId, Code = query.Code }, cancellation) };
            case RunnerQueryKind.Key when engine is not null:
                await accounts.Change(registrationId, engine, secret => secret with { ApiKey = string.IsNullOrEmpty(query.ApiKey) ? null : query.ApiKey }, cancellation);
                return new() { QueryId = query.Id };
            case RunnerQueryKind.Usage when engine is not null:
                EngineUsage usage = await worker.Send(new GetUsage { Engine = new() { EngineId = engine, Provider = query.Provider, SignIn = query.SignInId, ApiKey = saved, Address = query.Address } }, cancellation);
                return new() { QueryId = query.Id, Usage = usage.Windows };
            case RunnerQueryKind.Ask when engine is not null:
                EngineSpec asked = new() { EngineId = engine, Provider = query.Provider, SignIn = query.SignInId, ApiKey = saved, Address = query.Address, Server = query.Server, ServerCommand = start, IsOnePromptAtATime = query.IsOnePromptAtATime, ContextTokens = query.ContextTokens, Model = query.Model, Effort = query.Effort };
                EngineAnswer said = await feed.Ask(
                    worker,
                    new AskEngine { Engine = asked, Prompt = query.Prompt ?? string.Empty, Instructions = query.Instructions ?? string.Empty, AllowsWeb = query.AllowsWeb, Shape = query.Shape, JobId = query.Id },
                    asked,
                    query.Id,
                    (waits, ending) => client.Send(new ReportAnswer { QueryId = query.Id, Activity = waits ?? string.Empty }, ending),
                    cancellation: cancellation);
                if (said.IsUnavailable)
                {
                    Doubt();
                }

                return new() { QueryId = query.Id, Text = said.Text, Problem = said.Problem, Model = said.Model, Tokens = said.Tokens, Usage = said.Windows };
            case RunnerQueryKind.Image when query is { Image: not null, ImageJobId: not null, ImageService: not null }:
                return await images.Make(client, query, saved, cancellation);
            case RunnerQueryKind.ImageModels when query.ImageService is { } service:
                ModelList offered = await worker.Send(new ListImageServiceModels { Service = service, ApiKey = query.ApiKey ?? saved }, cancellation);
                return new() { QueryId = query.Id, Models = offered };
            default:
                return new() { QueryId = query.Id, Problem = "The runner does not know that question. Update it." };
        }
    }
}
