namespace Markwardt.Portal.Dev;

/// <summary>Where the portal's Spaces keep each suite's data. Looked up whenever it is needed, since the portal moves folders.</summary>
internal interface ISuiteFolders
{
    /// <summary>The folder of a group of a suite, which the portal makes.</summary>
    /// <param name="group">One of <see cref="DataGroups" />.</param>
    /// <param name="suiteId">The suite.</param>
    /// <param name="cancellation">Cancels the lookup.</param>
    /// <returns>The folder, or null when its Space cannot be reached or the group has none.</returns>
    Task<string?> Find(string group, string suiteId, CancellationToken cancellation = default);

    /// <summary>Notes on a suite where its data is now.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the lookup.</param>
    /// <returns>Whether its records can be reached.</returns>
    Task<bool> Resolve(SuiteState suite, CancellationToken cancellation = default);

    /// <summary>Refuses what would be stored in a Space without the free room portal admins ask for.</summary>
    /// <param name="group">One of <see cref="DataGroups" />.</param>
    /// <param name="suiteId">The suite.</param>
    /// <param name="cancellation">Cancels the check.</param>
    /// <returns>A task that ends once checked.</returns>
    /// <exception cref="DevException">There is too little room, or it cannot be reached.</exception>
    Task CheckRoom(string group, string suiteId, CancellationToken cancellation = default);

    /// <summary>Deletes a suite's own folders in every group of its data, apart from its backups.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="cancellation">Cancels the deletion.</param>
    /// <returns>A task that ends once deleted.</returns>
    Task Delete(string suiteId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="portal">The portal.</param>
/// <param name="logger">The log.</param>
internal sealed class SuiteFolders([FromKeyedServices(DevModule.Key)] IPortal portal, ILogger<SuiteFolders> logger) : ISuiteFolders
{
    /// <inheritdoc />
    public async Task<string?> Find(string group, string suiteId, CancellationToken cancellation = default)
    {
        try
        {
            return await portal.Spaces.Folder(group, suiteId, cancellation);
        }
        catch (Exception exception) when (exception is PortalSpaceException or IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(exception, "The {Group} of the suite {Suite} cannot be reached.", group, suiteId);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<bool> Resolve(SuiteState suite, CancellationToken cancellation = default)
    {
        string? location = await Find(DataGroups.Repositories, suite.Id, cancellation);
        suite.ReleaseRoot = await Find(DataGroups.Releases, suite.Id, cancellation);
        suite.AttachmentRoot = await Find(DataGroups.Attachments, suite.Id, cancellation);
        suite.Location = location ?? suite.Location;
        return location is not null;
    }

    /// <inheritdoc />
    public async Task CheckRoom(string group, string suiteId, CancellationToken cancellation = default)
    {
        try
        {
            await portal.Spaces.CheckRoom(group, suiteId, cancellation);
        }
        catch (PortalSpaceException exception)
        {
            throw new DevException(exception.Message);
        }
    }

    /// <inheritdoc />
    public async Task Delete(string suiteId, CancellationToken cancellation = default)
    {
        // The portal gave each of these to this suite alone, so what is in them is the suite's.
        foreach (string group in DataGroups.OfSuite)
        {
            if (await Find(group, suiteId, cancellation) is { } folder)
            {
                try
                {
                    Paths.Delete(folder);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(exception, "Not all of the folder {Folder} could be deleted.", folder);
                }
            }
        }
    }
}
