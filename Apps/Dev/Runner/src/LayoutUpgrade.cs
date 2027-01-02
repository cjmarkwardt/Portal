namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Drops what an earlier version kept in another way: all of it can be fetched from Dev again.
/// </summary>
internal interface ILayoutUpgrade
{
    /// <summary>Puts what is no longer read aside, which is quick, and so is done before anything is run.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task that completes once none of it is in the way.</returns>
    Task SetAside(CancellationToken cancellation = default);

    /// <summary>Deletes what was put aside, which may be many GB.</summary>
    void Delete();
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="configs">Remembers that it was done.</param>
internal sealed class LayoutUpgrade(RunnerPaths paths, IConfigStore configs) : ILayoutUpgrade
{
    private readonly int current = 1;

    private string Aside => Path.Combine(paths.Root, "aside");

    /// <inheritdoc />
    public async Task SetAside(CancellationToken cancellation = default)
    {
        if (await configs.Read(cancellation) is not { } config || config.Layout >= current)
        {
            return;
        }

        foreach (string folder in (string[])[paths.Copies, paths.Suites, Path.Combine(paths.Root, "blobs")])
        {
            if (Directory.Exists(folder))
            {
                Directory.CreateDirectory(Aside);
                Directory.Move(folder, Path.Combine(Aside, $"{Path.GetFileName(folder)}-{Guid.NewGuid():N}"));
            }
        }

        await configs.Change(saved => saved! with { Layout = current }, cancellation);
    }

    /// <inheritdoc />
    public void Delete()
        => Folders.Delete(Aside);
}
