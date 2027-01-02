namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Runs git on a suite's machine, never taking settings, hooks or programs from anywhere the AI can write.
/// </summary>
internal interface IGit
{
    /// <summary>Runs git, whatever it answers.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="call">The call.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>How it ended.</returns>
    Task<CommandResult> Try(SuiteSpace space, GitCall call, CancellationToken cancellation = default);

    /// <summary>Runs git, which must succeed.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="call">The call.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>What it wrote.</returns>
    /// <exception cref="WorkerException">It failed.</exception>
    Task<string> Run(SuiteSpace space, GitCall call, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Git : IGit
{
    /// <inheritdoc />
    public async Task<CommandResult> Try(SuiteSpace space, GitCall call, CancellationToken cancellation = default)
    {
        List<string> arguments =
        [
            "git",
            "-c", "core.hooksPath=/dev/null",
            "-c", "core.fsmonitor=false",
            "-c", "gc.auto=0",
            "-c", "maintenance.auto=false",
            "-c", "core.quotePath=false",
            "-c", "core.autocrlf=false",
            "-c", "core.attributesFile=/dev/null",
            "-c", "core.excludesFile=/dev/null",
            "-c", "gc.auto=0",
            "-c", "maintenance.auto=false",
            "-c", $"filter.lfs.clean=sh {$"{space.Root}/lfs-filter".Quoted()} clean %f",
            "-c", $"filter.lfs.smudge=sh {$"{space.Root}/lfs-filter".Quoted()} smudge %f",

            // Larger files count as binary: they are neither compared by line nor held in memory.
            "-c", "core.bigFileThreshold=10m",
            "-c", "filter.lfs.required=true",
            $"--git-dir={call.Directory}"
        ];

        if (call.WorkTree is not null)
        {
            arguments.Add($"--work-tree={call.WorkTree}");
        }

        arguments.AddRange(call.Arguments);
        Dictionary<string, string> environment = new()
        {
            ["GIT_CONFIG_GLOBAL"] = "/dev/null",
            ["GIT_CONFIG_NOSYSTEM"] = "1",
            ["GIT_ATTR_NOSYSTEM"] = "1",
            ["GIT_TERMINAL_PROMPT"] = "0",
            ["GIT_AUTHOR_NAME"] = "Dev",
            ["GIT_AUTHOR_EMAIL"] = "dev@localhost",
            ["GIT_COMMITTER_NAME"] = "Dev",
            ["GIT_COMMITTER_EMAIL"] = "dev@localhost",
            ["LC_ALL"] = "C.UTF-8"
        };

        foreach (KeyValuePair<string, string> variable in call.Environment)
        {
            environment[variable.Key] = variable.Value;
        }

        using MemoryStream? input = call.Input is null ? null : new(Encoding.UTF8.GetBytes(call.Input));
        return await space.Machine.Run(new MachineCommand { Arguments = arguments, Folder = call.WorkTree ?? space.Root, Environment = environment, Input = call.InputStream ?? input, Output = call.Output, IsWhole = true }, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> Run(SuiteSpace space, GitCall call, CancellationToken cancellation = default)
    {
        CommandResult result = await Try(space, call, cancellation);
        return result.IsSuccess ? result.Output : throw new WorkerException($"git {call.Arguments[0]} failed: {result.Tail}");
    }
}
