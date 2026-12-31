namespace Markwardt.Portal.Dev.Runner;

/// <summary>Has an engine write something that alters no file, such as a title or a summary.</summary>
internal interface IAskRunner
{
    /// <summary>Asks and tells Dev the answer.</summary>
    /// <param name="registrationId">The registration it is for, whose engines, keys and sign-ins it uses.</param>
    /// <param name="client">Talks to Dev as that registration.</param>
    /// <param name="job">The job.</param>
    /// <param name="cancellation">Gives it up and reports nothing.</param>
    /// <returns>A task that completes once Dev knows.</returns>
    Task Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="worker">The local worker.</param>
/// <param name="accounts">The keys of engines.</param>
internal sealed class AskRunner(ILocalWorker worker, IAccountStore accounts) : IAskRunner
{
    /// <inheritdoc />
    public async Task Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = "Text engines run on Linux only.", IsUnprompted = true }, cancellation);
            return;
        }

        FinishJob finished;
        try
        {
            EngineSpec engine = await accounts.Spec(registrationId, job, cancellation);
            await client.Send(new ReportJob { JobId = job.Id, Activity = "Working" }, cancellation);
            EngineAnswer answer = await worker.Send(new AskEngine { Engine = engine, Prompt = job.Prompt ?? string.Empty, Instructions = job.Instructions ?? string.Empty, AllowsWeb = job.AllowsWeb }, cancellation);
            finished = new()
            {
                JobId = job.Id,
                Success = answer.Problem is null,
                Summary = answer.Problem is null ? answer.Text : null,
                Error = answer.Problem,
                Paused = answer.IsLimit,
                Tokens = answer.Tokens,
                Windows = answer.Windows,
            };
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException)
        {
            finished = new() { JobId = job.Id, Success = false, Error = exception.Message, IsUnprompted = true };
        }

        await client.Send(finished, CancellationToken.None);
    }
}

/// <summary>What a job says of its engine.</summary>
internal static class JobEngines
{
    extension(IAccountStore accounts)
    {
        /// <summary>The engine a job runs on, with what only the runner knows of it.</summary>
        /// <param name="registrationId">The registration.</param>
        /// <param name="job">The job.</param>
        /// <param name="cancellation">Ends the wait.</param>
        /// <returns>The engine.</returns>
        public async Task<EngineSpec> Spec(string registrationId, RunnerJob job, CancellationToken cancellation = default)
        {
            string engine = job.EngineId ?? "local";
            if (job.SignInId is { } signIn)
            {
                await accounts.Change(registrationId, engine, secret => secret with { SignIn = signIn }, cancellation);
            }

            return new()
            {
                EngineId = engine,
                Provider = Enum.TryParse(job.Provider, true, out ProviderKind provider) ? provider : ProviderKind.Claude,
                ApiKey = (await accounts.Find(registrationId, engine, cancellation)).ApiKey,
                SignIn = job.SignInId,
                Server = job.Server,
                Model = job.Model,
                Effort = job.Effort,
            };
        }
    }
}
