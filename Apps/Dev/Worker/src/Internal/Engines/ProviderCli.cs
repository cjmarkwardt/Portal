namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The providers' command line tools.
/// </summary>
internal interface IProviderCli
{
    /// <summary>Finds a tool.</summary>
    /// <param name="name">Its command's name.</param>
    /// <returns>Its path, or where it would be installed when it is not there.</returns>
    string Find(string name);

    /// <summary>Runs a command to its end.</summary>
    /// <param name="command">The command.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="limit">How long it may take, after which it failed.</param>
    /// <param name="variables">Variables it gets besides those of this process.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>How it ended.</returns>
    /// <exception cref="Win32Exception">There is no such command.</exception>
    Task<CliResult> Run(string command, IReadOnlyList<string> arguments, TimeSpan limit, IReadOnlyDictionary<string, string>? variables = null, CancellationToken cancellation = default);

    /// <summary>
    /// Checks that Claude's or Codex's tool can say which models there really are: without one, or signed out, it has at
    /// most a list built into it.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="command">Its command.</param>
    /// <param name="apiKey">The key used in place of a sign-in.</param>
    /// <param name="place">What a problem calls this machine.</param>
    /// <param name="variables">Variables that make the tool use a sign-in.</param>
    /// <param name="cancellation">Cancels the check.</param>
    /// <returns>What is wrong, or null.</returns>
    Task<string?> Problem(ProviderKind provider, string command, string? apiKey, string place, IReadOnlyDictionary<string, string>? variables = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ProviderCli : IProviderCli
{
    private readonly TimeSpan checkLimit = TimeSpan.FromSeconds(20);

    // A service does not get the PATH of its user's shell, so where the installers put the tools is looked in too.
    /// <inheritdoc />
    public string Find(string name)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local = Path.Combine(home, ".local", "bin", name);
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, name))
            .Append(local)
            .Append(Path.Combine(home, ".opencode", "bin", name))
            .FirstOrDefault(File.Exists) ?? local;
    }

    /// <inheritdoc />
    public async Task<CliResult> Run(string command, IReadOnlyList<string> arguments, TimeSpan limit, IReadOnlyDictionary<string, string>? variables = null, CancellationToken cancellation = default)
    {
        ProcessStartInfo start = new(command, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach ((string name, string value) in variables ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start)!;
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(limit);
        try
        {
            process.StandardInput.Close();
            Task<string> output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            Task<string> error = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            return new CliResult { Success = process.ExitCode == 0, Output = await output + await error };
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            cancellation.ThrowIfCancellationRequested();
            return new CliResult { Success = false, Output = "It took too long." };
        }
    }

    /// <inheritdoc />
    public async Task<string?> Problem(ProviderKind provider, string command, string? apiKey, string place, IReadOnlyDictionary<string, string>? variables = null, CancellationToken cancellation = default)
    {
        string[] signedIn = provider == ProviderKind.Claude ? ["auth", "status"] : ["login", "status"];
        try
        {
            if (apiKey is null && !(await Run(command, signedIn, checkLimit, variables, cancellation)).Success)
            {
                return $"{provider} is not signed in on {place}.";
            }

            // Codex answers this from a list of its own when signed out, so it only counts after the sign-in.
            return provider != ProviderKind.Codex || (await Run(command, ["debug", "models"], checkLimit, variables, cancellation)).Success
                ? null
                : $"The models of Codex could not be read on {place}.";
        }
        catch (Win32Exception)
        {
            return $"{provider} is not installed on {place}.";
        }
    }
}
