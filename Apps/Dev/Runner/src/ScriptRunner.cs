namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Runs a script of a release in isolation, with no AI: its files are brought here, the local worker runs it, and what
/// it handed back is sent to Dev.
/// </summary>
internal interface IScriptRunner
{
    /// <summary>Runs the script and tells Dev how it went.</summary>
    /// <param name="registrationId">The registration it is for.</param>
    /// <param name="client">Talks to Dev as that registration.</param>
    /// <param name="job">The job.</param>
    /// <param name="cancellation">Stops the script and reports nothing.</param>
    /// <returns>A task that completes once Dev knows.</returns>
    Task Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="worker">The local worker.</param>
/// <param name="fetcher">Fetches states.</param>
/// <param name="contents">Holds release files.</param>
/// <param name="feed">Follows the worker.</param>
internal sealed class ScriptRunner(RunnerPaths paths, ILocalWorker worker, IStateFetcher fetcher, IContentStore contents, IWorkerFeed feed) : IScriptRunner
{
    // A Deploy's script is alone in a folder beside the one holding the files it sends.
    private readonly string scriptFolder = "script";

    /// <inheritdoc />
    public async Task Run(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = "Release scripts run on Linux only.", IsUnprompted = true }, cancellation);
            return;
        }

        string input = Path.Combine(paths.Temporary, job.Id);
        string output = $"{input}-output";
        try
        {
            SuiteRef suite = paths.Suite(registrationId, job.SuiteId);
            Directory.CreateDirectory(suite.Location);
            await client.Send(new ReportJob { JobId = job.Id, Activity = "Getting files" }, cancellation);

            bool isDeploy = job.Step == ReleaseStep.Deploy;
            string script = job.Script ?? throw new InvalidDataException("There is no script.");
            ProductSource? source = null;
            Directory.CreateDirectory(input);
            if (isDeploy)
            {
                // All of the product a Deploy gets is this one file, as it was approved.
                script = Path.GetFileName(script);
                string place = Path.Combine(input, scriptFolder);
                Directory.CreateDirectory(place);
                await File.WriteAllTextAsync(paths.Within(place, script), job.ScriptContent ?? throw new InvalidDataException("There is no script."), cancellation);
            }
            else
            {
                SourceManifest manifest = await client.Send(new GetSourceManifest { JobId = job.Id }, cancellation);
                SourceState state = manifest.Sources[0];
                await using (JobReporter reporter = new(client, job.Id))
                {
                    await fetcher.Bring(client, job.Id, state, new SuitePlace(worker, suite), reporter, cancellation);
                }

                if (state.IsMerged)
                {
                    await worker.Send(new KeepLine { Suite = suite, ProductId = state.ProductId, LineId = state.LineId, Commit = state.Commit }, cancellation);
                }

                source = new() { ProductId = state.ProductId, Name = state.Name, LineId = state.LineId, Commit = state.Commit };
            }

            foreach (string name in job.Folders.Where(name => source is null || name != source.Name))
            {
                Directory.CreateDirectory(paths.Within(input, name));
            }

            foreach (RunnerAttachment file in job.Attachments)
            {
                await contents.Place(client, job.Id, file.Id, paths.Within(input, file.Name), cancellation);
            }

            await worker.Send(new RunScript
            {
                JobId = job.Id,
                Suite = suite,
                ProductId = job.ProductId,
                Name = job.ProductFolder,
                Source = source,
                Folder = input,
                Uses = isDeploy ? [scriptFolder] : [.. job.Folders.Skip(1)],
                Script = script,
                Version = job.Version,
                Secrets = job.Environment,
                OutputFolder = output,
                ChangeId = job.UnmergedId,
                IsDeploy = isDeploy,
            }, cancellation);

            WorkerEvent end = await Follow(client, job.Id, cancellation);
            bool isSuccess = end.Kind == WorkerEventKind.Finished && end.Success;
            List<HandedFile> handed = [.. end.Files.Select(file => new HandedFile { Name = file.Name, Size = file.Size, Sha256 = file.Sha256 })];
            if (handed.Count > 0)
            {
                // Much of a release is often the same as in the one before.
                FilesWanted wanted = await client.Send(new OfferFiles { JobId = job.Id, Files = handed }, cancellation);
                foreach (string name in wanted.Names.Where(name => handed.Any(file => file.Name == name)))
                {
                    await client.Upload(job.Id, name, paths.Within(output, name), cancellation);
                }

                foreach (HandedFile file in handed)
                {
                    contents.Keep(file.Sha256, paths.Within(output, file.Name));
                }
            }

            await client.Send(new FinishJob
            {
                JobId = job.Id,
                Success = isSuccess,
                Error = isSuccess ? null : end.Text,
                Files = handed,

                // The worker failing to run it is not the script failing.
                IsUnprompted = end.Kind == WorkerEventKind.Failed,
            }, cancellation);
        }
        catch (OperationCanceledException)
        {
            await worker.Send(new CancelJob { JobId = job.Id }, CancellationToken.None);
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException)
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = exception.Message, IsUnprompted = true }, CancellationToken.None);
        }
        finally
        {
            foreach (string folder in (string[])[input, output])
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }

    private async Task<WorkerEvent> Follow(IDevClient client, string jobId, CancellationToken cancellation)
    {
        while (true)
        {
            foreach (WorkerEvent item in await feed.Next(jobId, cancellation))
            {
                switch (item.Kind)
                {
                    case WorkerEventKind.Queued or WorkerEventKind.Step when item.Text.Length > 0:
                        await client.Send(new ReportJob { JobId = jobId, Activity = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Output:
                        await client.Send(new ReportJob { JobId = jobId, Output = item.Text }, cancellation);
                        break;
                    case WorkerEventKind.Status:
                        await client.Send(new ReportJob { JobId = jobId, Output = item.Text + "\n" }, cancellation);
                        break;
                    case WorkerEventKind.Finished or WorkerEventKind.Failed:
                        return item;
                    default:
                        break;
                }
            }
        }
    }
}
