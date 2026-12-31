namespace Markwardt.Portal.Tests;

/// <summary>
/// The computer's git and git lfs, as someone who has nothing set up but Git LFS, reaching the portal's names through
/// it as a proxy since nothing else knows them.
/// </summary>
internal sealed class GitClient : IDisposable
{
    private readonly TempFolder folder = new();

    private readonly int port;

    private readonly string? askpass;

    private GitClient(int port, string? token)
    {
        this.port = port;
        if (token is not null)
        {
            // What git runs when it would ask at a terminal.
            askpass = folder.File("askpass.sh");
            File.WriteAllText(askpass, $"#!/bin/sh\ncase \"$1\" in Username*) echo git;; *) echo '{token}';; esac\n");
            File.SetUnixFileMode(askpass, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Where it works.</summary>
    public string Folder => folder.Path;

    public static async Task<GitClient> Start(int port, string? token = null)
    {
        GitClient client = new(port, token);
        await client.Must(client.Folder, "lfs", "install", "--skip-repo");
        await client.Must(client.Folder, "config", "--global", "user.name", "Test");
        await client.Must(client.Folder, "config", "--global", "user.email", "test@example.test");
        return client;
    }

    /// <summary>Runs git, which must succeed.</summary>
    public async Task<string> Must(string directory, params string[] arguments)
    {
        (int code, string output) = await Run(directory, arguments);
        Assert.True(code == 0, $"git {string.Join(' ', arguments)} ended with {code}: {output}");
        return output;
    }

    /// <summary>Runs git.</summary>
    public async Task<(int Code, string Output)> Run(string directory, params string[] arguments)
    {
        ProcessStartInfo start = new("git", arguments) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string name in start.Environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.Ordinal) || name.EndsWith("_proxy", StringComparison.OrdinalIgnoreCase) || name == "SSH_ASKPASS").ToList())
        {
            start.Environment.Remove(name);
        }

        start.Environment["HOME"] = folder.Path;
        start.Environment["XDG_CONFIG_HOME"] = folder.File("config");
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["http_proxy"] = $"http://127.0.0.1:{port}";
        start.Environment["LC_ALL"] = "C";
        if (askpass is not null)
        {
            start.Environment["GIT_ASKPASS"] = askpass;
        }

        using Process process = Process.Start(start)!;
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(90));
        Task<string> output = process.StandardOutput.ReadToEndAsync(limit.Token);
        Task<string> errors = process.StandardError.ReadToEndAsync(limit.Token);
        await process.WaitForExitAsync(limit.Token);
        return (process.ExitCode, await output + await errors);
    }

    /// <inheritdoc />
    public void Dispose()
        => folder.Dispose();
}
