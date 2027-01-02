namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Runs a local action: a single-file C# script of a product, with the user's own rights.
/// </summary>
internal interface IActionRunner
{
    /// <summary>Fetches the files, restores, builds and runs the script, and tells Dev how far it is and how it went.</summary>
    /// <param name="client">Tells Dev, signed in as whoever the run is for.</param>
    /// <param name="job">The job.</param>
    /// <param name="cancellation">Stops the script.</param>
    /// <returns>A task that completes once Dev knows.</returns>
    Task Run(IDevClient client, RunnerJob job, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="dotnet">Gives the SDK.</param>
/// <param name="copies">Holds the files a script runs on.</param>
/// <param name="desktop">Lets a script open windows.</param>
/// <param name="network">Says whether IPv6 is to be left out.</param>
/// <param name="buildLimit">How long restoring and building may take together.</param>
internal sealed class ActionRunner(RunnerPaths paths, IDotnet dotnet, ICopyStore copies, IDesktop desktop, INetwork network, TimeSpan? buildLimit = null) : IActionRunner
{
    private readonly TimeSpan limit = buildLimit ?? TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task Run(IDevClient client, RunnerJob job, CancellationToken cancellation = default)
    {
        string output = Path.Combine(paths.Temporary, job.Id);
        Directory.CreateDirectory(output);
        string? error = null;
        List<HandedFile> handed = [];

        // Dev refusing the run's ticket means the run is over, so there is nothing left to do it for.
        using CancellationTokenSource stopped = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        try
        {
            await using JobReporter reporter = new(client, job.Id, () => Stop(stopped));
            reporter.Show("Getting files");
            SourceManifest manifest = await client.Send(new GetSourceManifest { JobId = job.Id }, stopped.Token);
            using ICopy copy = await copies.Prepare(client, job, manifest, reporter, stopped.Token);
            string folder = paths.Within(copy.Folder, job.ProductFolder);
            string script = paths.Within(folder, job.Script ?? throw new InvalidDataException("There is no script."));
            error = await Steps(job, folder, script, output, reporter, stopped.Token);
            foreach (string file in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories))
            {
                handed.Add(new() { Name = Keep(file, out long size), Size = size, Sha256 = string.Empty });
            }
        }
        catch (OperationCanceledException) when (stopped.IsCancellationRequested)
        {
            error = "Cancelled.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or HttpRequestException)
        {
            error = exception.Message;
        }
        finally
        {
            Directory.Delete(output, true);
        }

        try
        {
            await client.Send(new FinishJob { JobId = job.Id, Success = error is null, Error = error, Files = handed }, CancellationToken.None);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
        {
            // Stopped or otherwise ended there already.
        }
    }

    private void Stop(CancellationTokenSource stopped)
    {
        try
        {
            stopped.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // Restoring and building apart from running, so that what they print is seen and they cannot hang a run for ever.
    private async Task<string?> Steps(RunnerJob job, string folder, string script, string output, IJobReporter reporter, CancellationToken cancellation)
    {
        Dictionary<string, string> environment = new(await desktop.Variables(cancellation));
        foreach ((string name, string value) in job.Environment ?? new Dictionary<string, string>())
        {
            environment[name] = value;
        }

        environment["DEV_VERSION"] = job.Version ?? string.Empty;
        environment["DEV_OUTPUT"] = output;
        if (await network.IsIpv6Broken(cancellation))
        {
            environment["DOTNET_SYSTEM_NET_DISABLEIPV6"] = "1";
            reporter.Write("IPv6 cannot reach NuGet here, so it is turned off for this run.");
        }

        string sdk = await dotnet.Sdk(cancellation);

        // Build servers would outlive the step, holding its output open and the script's files.
        Dictionary<string, string> building = new(environment)
        {
            ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0",
            ["MSBUILDDISABLENODEREUSE"] = "1",
            ["UseSharedCompilation"] = "false",
        };
        using (CancellationTokenSource timed = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            timed.CancelAfter(limit);
            (string Activity, string[] Arguments)[] steps = [("Restoring packages", ["restore", script]), ("Building", ["build", "--no-restore", script])];
            foreach ((string activity, string[] arguments) in steps)
            {
                reporter.Show(activity);
                try
                {
                    int code = await Start(sdk, arguments, folder, building, reporter, timed.Token);
                    if (code != 0)
                    {
                        return $"{activity} failed with exit code {code}.";
                    }
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    return $"{activity} was stopped: restoring and building may take {limit.TotalMinutes:0} minutes.";
                }
            }
        }

        reporter.Show("Running");
        int exit = await Start(sdk, ["run", "--no-build", script], folder, environment, reporter, cancellation);
        return exit == 0 ? null : $"The script ended with exit code {exit}.";
    }

    private async Task<int> Start(string command, string[] arguments, string folder, Dictionary<string, string> environment, IJobReporter reporter, CancellationToken cancellation)
    {
        ProcessStartInfo start = new(command, arguments)
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        foreach ((string name, string value) in environment)
        {
            start.Environment[name] = value;
        }

        using Process process = new() { StartInfo = start };
        process.OutputDataReceived += (_, line) => { if (line.Data is not null) { reporter.Write(line.Data); } };
        process.ErrorDataReceived += (_, line) => { if (line.Data is not null) { reporter.Write(line.Data); } };
        cancellation.ThrowIfCancellationRequested();
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellation);
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            throw;
        }
    }

    // Into the downloads folder, without replacing what is there.
    private string Keep(string file, out long size)
    {
        size = new FileInfo(file).Length;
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
