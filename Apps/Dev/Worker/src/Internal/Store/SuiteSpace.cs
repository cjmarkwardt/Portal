namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Where a suite's repositories, large files and copies are.
/// </summary>
internal sealed record SuiteSpace
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The machine they are on.</summary>
    public required IMachine Machine { get; init; }

    /// <summary>Their folder on that machine.</summary>
    public required string Root { get; init; }

    /// <summary>Held while git changes something.</summary>
    public required SemaphoreSlim Gate { get; init; }

    /// <summary>Gets a product's repository.</summary>
    /// <param name="productId">The product.</param>
    /// <returns>The folder.</returns>
    public string Repository(string productId)
        => $"{Root}/repos/{productId.AsId()}.git";

    /// <summary>Gets the folder of a change's copy, which holds the product and what it uses.</summary>
    /// <param name="changeId">The change.</param>
    /// <returns>The folder.</returns>
    public string Copy(string changeId)
        => $"{Root}/copies/{changeId.AsId()}";

    /// <summary>Gets the folder for what the AI of a change passes between its file tools and its commands, outside the copy.</summary>
    /// <param name="changeId">The change.</param>
    /// <returns>The folder.</returns>
    public string Temp(string changeId)
        => $"{Root}/temp/{changeId.AsId()}";

    /// <summary>Gets what git and the worker keep of a change's copy, outside the copy.</summary>
    /// <param name="changeId">The change.</param>
    /// <returns>The folder.</returns>
    public string Metadata(string changeId)
        => $"{Root}/gits/{changeId.AsId()}";

    /// <summary>Gets the file that records an update of a change that is prepared and not finished.</summary>
    /// <param name="changeId">The change.</param>
    /// <returns>The file.</returns>
    public string Update(string changeId)
        => $"{Root}/updates/{changeId.AsId()}";

    /// <summary>Gets the folder of the packs of a change that are to be sent to Dev.</summary>
    /// <param name="changeId">The change.</param>
    /// <returns>The folder.</returns>
    public string Outgoing(string changeId)
        => $"{Root}/outgoing/{changeId.AsId()}";

    /// <summary>Gets the folder of a release build or action run.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>The folder.</returns>
    public string Build(string jobId)
        => $"{Root}/build/{jobId.AsId()}";

    /// <summary>Holds <see cref="Gate" /> until what is returned is disposed.</summary>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>What releases it.</returns>
    public async Task<IDisposable> Lock(CancellationToken cancellation = default)
    {
        await Gate.WaitAsync(cancellation);
        return new Releaser(Gate);
    }
}
