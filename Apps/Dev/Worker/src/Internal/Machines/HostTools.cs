namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The programs the server must have installed, since it works on repositories with them.
/// </summary>
internal interface IHostTools
{
    /// <summary>Finds what is missing.</summary>
    /// <param name="cancellation">Cancels the check.</param>
    /// <returns>What to tell people, or null when nothing is.</returns>
    Task<string?> Problem(CancellationToken cancellation = default);

    /// <summary>Fails when something is missing.</summary>
    /// <param name="cancellation">Cancels the check.</param>
    /// <returns>A task that completes when nothing is.</returns>
    /// <exception cref="WorkerException">Something is missing.</exception>
    Task Require(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="host">This computer.</param>
internal sealed class HostTools(IMachine host) : IHostTools
{
    // The first with --attr-source, which merges need to follow .gitattributes without a working copy.
    private readonly Version oldest = new(2, 41);

    private bool isMet;

    /// <inheritdoc />
    public async Task<string?> Problem(CancellationToken cancellation = default)
    {
        if (isMet)
        {
            return null;
        }

        List<string> missing = [];
        CommandResult git = await host.Run(new MachineCommand { Arguments = ["git", "--version"] }, cancellation);

        if (!git.IsSuccess || Regex.Match(git.Output, @"[0-9]+\.[0-9]+") is not { Success: true } version || Version.Parse(version.Value) < oldest)
        {
            missing.Add($"git {oldest} or newer");
        }

        if (!(await host.Run(new MachineCommand { Arguments = ["git-lfs", "version"] }, cancellation)).IsSuccess)
        {
            missing.Add("git-lfs");
        }

        isMet = missing.Count == 0;
        return isMet ? null : $"Dev needs {string.Join(" and ", missing)} installed on the server (on Ubuntu: sudo apt install git git-lfs).";
    }

    /// <inheritdoc />
    public async Task Require(CancellationToken cancellation = default)
    {
        if (await Problem(cancellation) is { } problem)
        {
            throw new WorkerException(problem);
        }
    }
}
