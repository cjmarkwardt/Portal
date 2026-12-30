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
/// <param name="copies">Holds the files a script runs on.</param>
/// <param name="feed">Follows the worker.</param>
internal sealed class ScriptRunner(RunnerPaths paths, ILocalWorker worker, ICopyStore copies, IWorkerFeed feed) : IScriptRunner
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
        ICopy? copy = null;
        try
        {
            SuiteRef suite = new() { Id = job.SuiteId, Location = paths.Within(Path.Combine(paths.Suites, registrationId), job.SuiteId) };
            Directory.CreateDirectory(suite.Location);
            await client.Send(new ReportJob { JobId = job.Id, Activity = "Getting files" }, cancellation);

            bool isDeploy = job.Step == ReleaseStep.Deploy;
            string script = job.Script ?? throw new InvalidDataException("There is no script.");
            string folder = input;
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
                copy = await copies.Prepare(client, job with { CopyKey = $"{registrationId}-{job.CopyKey}" }, manifest, cancellation: cancellation);
                folder = copy.Folder;
            }

            foreach (string name in job.Folders)
            {
                Directory.CreateDirectory(paths.Within(folder, name));
            }

            foreach (RunnerAttachment file in job.Attachments)
            {
                await client.Download(job.Id, file.Id, paths.Within(folder, file.Name), cancellation: cancellation);
            }

            await worker.Send(new RunScript
            {
                JobId = job.Id,
                Suite = suite,
                ProductId = job.ProductId,
                Name = job.ProductFolder,
                Folder = folder,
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
            foreach (WorkerFile file in end.Files)
            {
                await client.Upload(job.Id, file.Name, paths.Within(output, file.Name), cancellation);
            }

            await client.Send(new FinishJob
            {
                JobId = job.Id,
                Success = isSuccess,
                Error = isSuccess ? null : end.Text,
                OutputFiles = [.. end.Files.Select(file => file.Name)],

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
            copy?.Discard();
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
