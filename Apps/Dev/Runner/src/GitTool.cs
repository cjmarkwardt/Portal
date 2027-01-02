namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The git of this computer, which the runner gets itself where it can: on Windows a copy of its own, on Linux from the
/// distribution where that is allowed without asking.
/// </summary>
internal interface IGitTool
{
    /// <summary>Finds git, installing it when needed.</summary>
    /// <param name="cancellation">Cancels the install.</param>
    /// <returns>The command.</returns>
    /// <exception cref="IOException">There is none and it cannot be installed; the message says what to do.</exception>
    Task<string> Find(CancellationToken cancellation = default);

    /// <summary>Runs git without any setting, hook or filter of this computer.</summary>
    /// <param name="call">What to run.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>What it wrote.</returns>
    /// <exception cref="IOException">It failed.</exception>
    Task<string> Run(GitUse call, CancellationToken cancellation = default);
}

/// <summary>
/// A call of git on this computer.
/// </summary>
internal sealed record GitUse
{
    /// <summary>The repository.</summary>
    public required string Repository { get; init; }

    /// <summary>The folder with the files, when they are needed.</summary>
    public string? Folder { get; init; }

    /// <summary>The index used in place of the repository's.</summary>
    public string? Index { get; init; }

    /// <summary>The arguments.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>What it reads.</summary>
    public Stream? Input { get; init; }
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="commands">Runs commands.</param>
/// <param name="http">Fetches git for Windows.</param>
internal sealed class GitTool(RunnerPaths paths, ICommands commands, HttpClient http) : IGitTool
{
    // Git for Windows without what only people use, named with its checksum so that nothing else is ever run.
    private readonly string release = "https://github.com/git-for-windows/git/releases/download/v2.56.1.windows.2/";

    private readonly Dictionary<Architecture, (string Name, string Sha256)> packages = new()
    {
        [Architecture.X64] = ("MinGit-2.56.1.2-64-bit.zip", "e9a9cad9be796c049d2bf709aadb728d85615011675b8e0c67548bda66f30d28"),
        [Architecture.Arm64] = ("MinGit-2.56.1.2-arm64.zip", "84ae1d8b39131a6ad363004a3681cc9fa7490ce8eb82bc4f956fa047a2701caf")
    };

    private readonly string[][] installers =
    [
        ["apt-get", "install", "-y", "git"],
        ["dnf", "install", "-y", "git"],
        ["pacman", "-S", "--noconfirm", "--needed", "git"],
        ["zypper", "--non-interactive", "install", "git"],
        ["apk", "add", "git"]
    ];

    private readonly SemaphoreSlim gate = new(1, 1);

    private string? found;

    /// <inheritdoc />
    public async Task<string> Find(CancellationToken cancellation = default)
    {
        if (found is not null)
        {
            return found;
        }

        await gate.WaitAsync(cancellation);
        try
        {
            return found ??= OperatingSystem.IsWindows() ? await Windows(cancellation) : await Linux(cancellation);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<string> Run(GitUse call, CancellationToken cancellation = default)
    {
        string none = Path.Combine(paths.Repositories, "none");
        if (!File.Exists(none))
        {
            Directory.CreateDirectory(paths.Repositories);
            await File.WriteAllTextAsync(none, string.Empty, cancellation);
        }

        ProcessStartInfo start = new(
            await Find(cancellation),
            [
                "-c", "core.longpaths=true", "-c", "core.symlinks=false", "-c", "core.autocrlf=false", "-c", "core.safecrlf=false", "-c", "core.fsmonitor=false",
                "-c", "core.quotePath=false", "-c", "core.checkStat=minimal", "-c", "core.trustctime=false", "-c", $"core.hooksPath={none}", "-c", "gc.auto=0", "-c", "maintenance.auto=false",
                $"--git-dir={call.Repository}", .. call.Folder is null ? Array.Empty<string>() : [$"--work-tree={call.Folder}"], .. call.Arguments
            ])
        {
            WorkingDirectory = call.Folder ?? call.Repository,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            CreateNoWindow = true
        };

        // What surrounds the runner, such as a git it was started by, is none of this one's.
        foreach (string variable in start.Environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(variable);
        }

        start.Environment["GIT_CONFIG_GLOBAL"] = none;
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_ATTR_NOSYSTEM"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["LC_ALL"] = "C.UTF-8";
        if (call.Index is not null)
        {
            start.Environment["GIT_INDEX_FILE"] = call.Index;
        }

        using Process process = Process.Start(start) ?? throw new IOException("git did not start.");
        try
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync(cancellation);
            Task<string> error = process.StandardError.ReadToEndAsync(cancellation);
            Exception? broken = await Feed(process, call.Input, cancellation);
            await process.WaitForExitAsync(cancellation);
            string said = await error;
            return broken is null && process.ExitCode == 0 ? await output
                : throw new IOException(broken is null ? $"git {call.Arguments[0]} failed: {said.Trim()}" : $"The files could not be read: {broken.Message}", broken);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
            }
        }
    }

    // What ends early is not to be taken for whole, so git is ended rather than told that this was all.
    private async Task<Exception?> Feed(Process process, Stream? input, CancellationToken cancellation)
    {
        if (input is null)
        {
            process.StandardInput.Close();
            return null;
        }

        byte[] buffer = new byte[81920];
        while (true)
        {
            int count;
            try
            {
                count = await input.ReadAsync(buffer, cancellation);
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException)
            {
                process.Kill(true);
                return exception;
            }

            try
            {
                if (count == 0)
                {
                    process.StandardInput.Close();
                    return null;
                }

                await process.StandardInput.BaseStream.WriteAsync(buffer.AsMemory(0, count), cancellation);
            }
            catch (IOException)
            {
                // Git ended already and says why.
                return null;
            }
        }
    }

    private async Task<string> Linux(CancellationToken cancellation)
    {
        if (await IsThere("git", cancellation))
        {
            return "git";
        }

        foreach (string[] installer in installers)
        {
            if ((await commands.Run("sh", ["-c", "command -v \"$1\"", "sh", installer[0]], cancellation)).ExitCode != 0)
            {
                continue;
            }

            string[] command = Environment.UserName == "root" ? installer : ["sudo", "-n", .. installer];
            await commands.Run(command[0], command[1..], cancellation);
            return await IsThere("git", cancellation) ? "git" : throw new IOException($"This runner needs git. Install it with: sudo {string.Join(' ', installer)}");
        }

        throw new IOException("This runner needs git. Install it with the package manager of this computer.");
    }

    private async Task<string> Windows(CancellationToken cancellation)
    {
        if (!packages.TryGetValue(RuntimeInformation.OSArchitecture, out (string Name, string Sha256) package))
        {
            return await IsThere("git", cancellation) ? "git" : throw new IOException("This runner needs git. Install it from https://git-scm.com.");
        }

        string folder = Path.Combine(paths.Root, "git", Path.GetFileNameWithoutExtension(package.Name));
        string own = Path.Combine(folder, "cmd", "git.exe");
        if (File.Exists(own) && await IsThere(own, cancellation))
        {
            return own;
        }

        Directory.CreateDirectory(paths.Temporary);
        string archive = Path.Combine(paths.Temporary, $"{Guid.NewGuid():N}.zip");
        try
        {
            await using (FileStream target = new(archive, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                await using Stream content = await http.GetStreamAsync(release + package.Name, cancellation);
                await content.CopyToAsync(target, cancellation);
                target.Position = 0;
                if (Convert.ToHexStringLower(await SHA256.HashDataAsync(target, cancellation)) != package.Sha256)
                {
                    throw new IOException("Git for Windows arrived damaged.");
                }
            }

            string parent = Path.GetDirectoryName(folder)!;
            if (Directory.Exists(parent))
            {
                Directory.Delete(parent, true);
            }

            await ZipFile.ExtractToDirectoryAsync(archive, folder, cancellation);
        }
        finally
        {
            File.Delete(archive);
        }

        return await IsThere(own, cancellation) ? own : throw new IOException("Git for Windows does not start here.");
    }

    private async Task<bool> IsThere(string command, CancellationToken cancellation)
        => (await commands.Run(command, ["--version"], cancellation)).ExitCode == 0;
}
