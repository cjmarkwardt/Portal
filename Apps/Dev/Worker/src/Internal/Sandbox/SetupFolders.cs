namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Makes the folders Setup scripts run in.
/// </summary>
internal interface ISetupFolders
{
    /// <summary>Makes a folder holding the product's files Setup runs on, which it may alter.</summary>
    /// <param name="run">The run the image is for.</param>
    /// <param name="source">What Setup runs on.</param>
    /// <param name="folder">The folder, which is emptied first.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task that completes once they are there.</returns>
    Task Fill(ActionRun run, SetupSource source, string folder, CancellationToken cancellation = default);

    /// <summary>Removes such a folder.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="folder">The folder.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Remove(SuiteSpace space, string folder);
}

/// <inheritdoc />
/// <param name="copies">Gives the files of a line.</param>
/// <param name="folders">Copies and removes folders.</param>
internal sealed class SetupFolders(ICopyStore copies, IFolders folders) : ISetupFolders
{
    /// <inheritdoc />
    public async Task Fill(ActionRun run, SetupSource source, string folder, CancellationToken cancellation = default)
    {
        await folders.Remove(run.Space, [folder], cancellation);
        await run.Space.Machine.Shell("mkdir -p \"$1/.output\"", [folder], cancellation);

        if (source.Commit is null)
        {
            await folders.Clone(run.Space, source.Folder, $"{folder}/{run.Name}", cancellation);
            return;
        }

        using IHeldFolder read = await copies.Read(run.Space, run.ProductId, run.LineId!, source.Commit, cancellation);
        await folders.Clone(run.Space, read.Folder, $"{folder}/{run.Name}", cancellation);
    }

    /// <inheritdoc />
    public Task Remove(SuiteSpace space, string folder)
        => folders.Remove(space, [folder], CancellationToken.None);
}
