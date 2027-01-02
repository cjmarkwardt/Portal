namespace Markwardt.Portal.Dev.Runner;

/// <summary>Has an engine write something that alters no file, such as a title, or the answer to a question about a change or a line, whose files it then reads.</summary>
internal interface IAskRunner
{
    /// <summary>Asks and tells Dev the answer.</summary>
    /// <param name="registrationId">The registration it is for, whose engines, keys and sign-ins it uses.</param>
    /// <param name="client">Talks to Dev as that registration.</param>
    /// <param name="job">The job.</param>
    /// <param name="cancellation">Gives it up and reports nothing.</param>
    /// <returns>Once Dev knows, whether the engine could be used at all.</returns>
    Task<bool> Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="worker">The local worker.</param>
/// <param name="accounts">The keys of engines.</param>
/// <param name="servers">The commands that start model servers.</param>
/// <param name="fetcher">Fetches states.</param>
/// <param name="feed">Follows the worker.</param>
/// <param name="journals">Passes on what the AI asks of journals.</param>
internal sealed class AskRunner(RunnerPaths paths, ILocalWorker worker, IAccountStore accounts, IModelServers servers, IStateFetcher fetcher, IWorkerFeed feed, IJournalRelay journals) : IAskRunner
{
    /// <inheritdoc />
    public async Task<bool> Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = "Text engines run on Linux only.", IsUnprompted = true }, cancellation);
            return true;
        }

        FinishJob finished;
        bool isUsable = true;
        try
        {
            EngineSpec engine = await accounts.Spec(servers, registrationId, job, cancellation);
            await client.Send(new ReportJob { JobId = job.Id, Activity = "Working" }, cancellation);
            IRequest<EngineAnswer> question = job.Kind == RunnerJobKind.Chat
                ? await About(registrationId, client, job, engine, cancellation)
                : new AskEngine { Engine = engine, Prompt = job.Prompt ?? string.Empty, Instructions = job.Instructions ?? string.Empty, AllowsWeb = job.AllowsWeb, Shape = job.Shape, JobId = job.Id };
            EngineAnswer answer = await feed.Ask(
                worker,
                question,
                engine,
                job.Id,
                (waits, ending) => client.Send(new ReportJob { JobId = job.Id, Activity = waits ?? "Working" }, ending),
                question is AskAbout { Journals: not JournalAccess.None } ? (call, ending) => journals.Pass(client, job.Id, call, ending) : null,
                cancellation);
            isUsable = !answer.IsUnavailable && !answer.HelperUses.Any(use => use.IsUnavailable);
            finished = new()
            {
                JobId = job.Id,
                Success = answer.Problem is null,
                Summary = answer.Problem is null ? answer.Text : null,
                Error = answer.Problem,
                Paused = answer.IsLimit,
                Model = answer.Model,
                Tokens = answer.Tokens,
                Windows = answer.Windows,
                HelperUses = answer.HelperUses,
            };
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException)
        {
            // When the computer stops the runner, its worker may go first, which is no failure of the question.
            await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
            finished = new() { JobId = job.Id, Success = false, Error = exception.Message, IsUnprompted = true };
        }

        await client.Send(finished, CancellationToken.None);
        return isUsable;
    }

    private async Task<AskAbout> About(string registrationId, IDevClient client, RunnerJob job, EngineSpec engine, CancellationToken cancellation)
    {
        SuiteRef suite = paths.Suite(registrationId, job.SuiteId);
        Directory.CreateDirectory(suite.Location);
        SourceManifest manifest = await client.Send(new GetSourceManifest { JobId = job.Id }, cancellation);
        return new()
        {
            JobId = job.Id,
            Journals = job.Journals,
            Suite = suite,
            ChangeId = job.CopyKey.Length > 0 ? job.CopyKey : null,
            SessionId = job.SessionKey ?? job.Id,
            Products = await fetcher.Bring(worker, suite, client, job.Id, manifest.Sources, cancellation),
            Engine = engine,
            Helpers = await accounts.Helpers(servers, registrationId, job, cancellation),
            HelpsItself = job.HelpsItself,
            Prompt = manifest.Prompt ?? job.Prompt ?? string.Empty,
            Instructions = job.Instructions ?? string.Empty,
            Shape = job.Shape,
            History = job.History,
            Missed = job.Missed,
            Record = job.Record,
            IsOnce = job.IsOnce,
        };
    }
}

/// <summary>What a job says of its engine.</summary>
internal static class JobEngines
{
    extension(IAccountStore accounts)
    {
        /// <summary>The engine a job runs on, with what only the runner knows of it.</summary>
        /// <param name="servers">The commands that start model servers.</param>
        /// <param name="registrationId">The registration.</param>
        /// <param name="job">The job.</param>
        /// <param name="cancellation">Ends the wait.</param>
        /// <returns>The engine.</returns>
        public async Task<EngineSpec> Spec(IModelServers servers, string registrationId, RunnerJob job, CancellationToken cancellation = default)
        {
            string engine = job.EngineId ?? "local";
            ProviderKind provider = Enum.TryParse(job.Provider, true, out ProviderKind named) ? named : ProviderKind.Claude;
            return new()
            {
                EngineId = engine,
                Provider = provider,
                ApiKey = await accounts.Key(registrationId, engine, job.SignInId, cancellation),
                SignIn = job.SignInId,
                Address = job.Address,
                Connectors = job.Connectors,
                Server = job.Server,
                ServerCommand = provider == ProviderKind.Local ? await servers.Find(job.Server, cancellation) : null,
                IsOnePromptAtATime = job.IsOnePromptAtATime,
                ContextTokens = job.ContextTokens,
                Model = job.Model,
                Effort = job.Effort,
            };
        }

        /// <summary>The helpers of a job, each engine with what only the runner knows of it.</summary>
        /// <param name="servers">The commands that start model servers.</param>
        /// <param name="registrationId">The registration.</param>
        /// <param name="job">The job.</param>
        /// <param name="cancellation">Ends the wait.</param>
        /// <returns>The helpers, without those of a provider this runner does not know.</returns>
        public async Task<IReadOnlyList<HelperSpec>> Helpers(IModelServers servers, string registrationId, RunnerJob job, CancellationToken cancellation = default)
        {
            List<HelperSpec> helpers = [];
            foreach (JobHelper helper in job.Helpers)
            {
                if (Enum.TryParse(helper.Provider, true, out ProviderKind provider))
                {
                    helpers.Add(new()
                    {
                        Name = helper.Name,
                        Purpose = helper.Purpose,
                        Engine = new()
                        {
                            EngineId = helper.EngineId,
                            Provider = provider,
                            ApiKey = await accounts.Key(registrationId, helper.EngineId, helper.SignInId, cancellation),
                            SignIn = helper.SignInId,
                            Address = helper.Address,
                            Connectors = helper.Connectors,
                            Server = helper.Server,
                            ServerCommand = provider == ProviderKind.Local ? await servers.Find(helper.Server, cancellation) : null,
                            IsOnePromptAtATime = helper.IsOnePromptAtATime,
                            ContextTokens = helper.ContextTokens,
                            Model = helper.Model,
                            Effort = helper.Effort,
                        },
                    });
                }
            }

            return helpers;
        }

        // Which sign-in an engine uses is kept too, for what the runner asks of the engine by itself.
        private async Task<string?> Key(string registrationId, string engineId, string? signIn, CancellationToken cancellation)
        {
            if (signIn is not null)
            {
                await accounts.Change(registrationId, engineId, secret => secret with { SignIn = signIn }, cancellation);
            }

            return (await accounts.Find(registrationId, engineId, cancellation)).ApiKey;
        }
    }
}
