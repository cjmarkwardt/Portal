namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Runs a local action: a single-file C# script of a product, with the user's own rights.
/// </summary>
internal interface IActionRunner
{
    /// <summary>Runs the script and tells Dev how it went.</summary>
    /// <param name="job">The job.</param>
    /// <param name="copy">The copy to run in.</param>
    /// <param name="cancellation">Stops the script.</param>
    /// <returns>A task that completes once Dev knows.</returns>
    Task Run(RunnerJob job, ICopy copy, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="client">Tells Dev.</param>
/// <param name="dotnet">Gives the SDK.</param>
internal sealed class ActionRunner(RunnerPaths paths, IDevClient client, IDotnet dotnet) : IActionRunner
{
    /// <inheritdoc />
    public async Task Run(RunnerJob job, ICopy copy, CancellationToken cancellation = default)
    {
        string output = Path.Combine(paths.Temporary, job.Id);
        Directory.CreateDirectory(output);
        string? error = null;
        List<string> handed = [];
        try
        {
            string folder = paths.Within(copy.Folder, job.ProductName);
            string script = paths.Within(folder, job.Script ?? throw new InvalidDataException("There is no script."));
            Dictionary<string, string> uses = job.Products.Skip(1).ToDictionary(name => name, name => paths.Within(copy.Folder, name));
            ProcessStartInfo start = new(await dotnet.Sdk(cancellation), ["run", script])
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
            };
            foreach ((string name, string value) in job.Environment ?? new Dictionary<string, string>())
            {
                start.Environment[name] = value;
            }

            start.Environment["DEV_PRODUCT"] = job.ProductName;
            start.Environment["DEV_LINE"] = job.LineName;
            start.Environment["DEV_VERSION"] = job.Version ?? string.Empty;
            start.Environment["DEV_REBUILD"] = string.Empty;
            start.Environment["DEV_OUTPUT"] = output;
            start.Environment["DEV_USES"] = JsonSerializer.Serialize(uses);
            foreach ((string name, string path) in uses)
            {
                start.Environment[$"DEV_USE_{new string([.. name.Select(character => char.IsAsciiLetterOrDigit(character) ? char.ToUpperInvariant(character) : '_')])}"] = path;
            }

            await using (JobReporter reporter = new(client, job.Id))
            {
                using Process process = new() { StartInfo = start };
                process.OutputDataReceived += (_, line) => { if (line.Data is not null) { reporter.Write(line.Data); } };
                process.ErrorDataReceived += (_, line) => { if (line.Data is not null) { reporter.Write(line.Data); } };
                process.Start();
                process.StandardInput.Close();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                try
                {
                    await process.WaitForExitAsync(cancellation);
                    error = process.ExitCode == 0 ? null : $"The script ended with exit code {process.ExitCode}.";
                }
                catch (OperationCanceledException)
                {
                    process.Kill(true);
                    error = "Cancelled.";
                }
            }

            foreach (string file in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories))
            {
                handed.Add(Keep(file));
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or HttpRequestException)
        {
            error = exception.Message;
        }
        finally
        {
            Directory.Delete(output, true);
        }

        await client.Send(new FinishJob { JobId = job.Id, Success = error is null, Error = error, OutputFiles = handed }, CancellationToken.None);
    }

    // Into the downloads folder, without replacing what is there.
    private string Keep(string file)
    {
        Directory.CreateDirectory(paths.Downloads);
        string name = Path.GetFileName(file);
        string target = Path.Combine(paths.Downloads, name);
        for (int number = 2; File.Exists(target); number++)
        {
            target = Path.Combine(paths.Downloads, $"{Path.GetFileNameWithoutExtension(name)} ({number}){Path.GetExtension(name)}");
        }

        File.Move(file, target);
        return Path.GetFileName(target);
    }
}
