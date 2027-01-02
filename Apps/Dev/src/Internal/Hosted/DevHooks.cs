namespace Markwardt.Portal.Dev;

/// <summary>What the portal asks of Dev.</summary>
/// <param name="portal">The portal, for the data folder.</param>
/// <param name="store">The state.</param>
/// <param name="database">The databases.</param>
/// <param name="people">The users.</param>
/// <param name="pausing">Brings Dev to rest.</param>
/// <param name="removal">Deletes what accounts had.</param>
/// <param name="stopping">Stops what disabled accounts do.</param>
/// <param name="exporting">Writes what an account has.</param>
/// <param name="upgrade">Deletes what was made before Spaces.</param>
/// <param name="runners">Removes the runners of an account taken back by the owner of its address.</param>
/// <param name="tokens">Revokes the access tokens of git with them.</param>
internal sealed class DevHooks([FromKeyedServices(DevModule.Key)] IPortal portal, IStore store, IDatabase database, IPeople people, IPausing pausing, IAccountRemoval removal, IAccountStop stopping, IAccountExport exporting, ILegacyUpgrade upgrade, IRunnerService runners, IGitTokens tokens) : IPortalModuleHooks
{
    private readonly string records = "dev.db";

    /// <inheritdoc />
    public Task EnterMaintenance(CancellationToken cancellation = default)
        => pausing.Enter(cancellation);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeletionWarnings(string userId, CancellationToken cancellation = default)
    {
        await people.Refresh(cancellation: cancellation);
        return await store.Run(
            () => (IReadOnlyList<string>)[.. store.Suites
                .Where(suite => suite.Data.Members.GetValueOrDefault(userId)?.Role == Role.Owner
                    && !suite.Data.Members.Any(member => member.Key != userId && member.Value.Role == Role.Owner && people.Find(member.Key) is not null))
                .Select(suite => $"The suite {suite.Data.Name} is left without an owner.")
                .Order(StringComparer.OrdinalIgnoreCase)],
            cancellation);
    }

    /// <inheritdoc />
    public Task DeleteAccount(string userId, bool withContent, CancellationToken cancellation = default)
        => removal.Delete(userId, withContent, cancellation);

    /// <inheritdoc />
    public Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
        // Nothing is undone: an engine is used again as soon as its owner may sign in.
        => disabled ? stopping.Stop(userId, cancellation) : people.Refresh(cancellation: cancellation);

    /// <inheritdoc />
    public Task ForgetDevices(string userId, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                foreach (RunnerData runner in store.Global.Runners.Where(runner => runner.UserId == userId && !runner.IsRemoved).ToList())
                {
                    runners.Remove(runner.Id);
                }

                tokens.Forget(userId);
            },
            cancellation);

    /// <inheritdoc />
    public Task Export(string userId, IPortalExport export, CancellationToken cancellation = default)
        => exporting.Write(userId, export, cancellation);

    /// <inheritdoc />
    public async Task Backup(string folder, CancellationToken cancellation = default)
    {
        // Large data is in the Spaces; only what is kept for all of Dev is apart from it.
        string file = Path.Combine(portal.DataFolder, records);
        if (File.Exists(file))
        {
            await database.Copy(file, Path.Combine(folder, records), cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Restore(string folder, CancellationToken cancellation = default)
    {
        string source = Path.Combine(folder, records);
        if (!File.Exists(source))
        {
            return;
        }

        await store.Hold(
            async file =>
            {
                // Tokens stay as they are now, as logins do: one revoked since the backup would otherwise work again.
                GlobalState current = new();
                if (File.Exists(file))
                {
                    try
                    {
                        await database.Load(file, current.All, cancellation);
                    }
                    catch (Exception exception) when (exception is SqliteException or JsonException)
                    {
                        // What cannot be read holds nothing to keep, and must not stand in the way of a restore.
                        current = new();
                    }
                }

                foreach (string suffix in (string[])["-wal", "-shm", "-journal", ""])
                {
                    File.Delete(file + suffix);
                }

                await database.Copy(source, file, cancellation);

                // What was waiting to be done then has been done, or is no longer wanted.
                GlobalState state = new();
                await database.Load(file, state.All, cancellation);
                foreach (OutboxData item in state.Outbox.ToList())
                {
                    state.Outbox.Remove(item.Id);
                }

                foreach (ControlData control in state.Controls.ToList())
                {
                    state.Controls.Remove(control.Id);
                }

                foreach (RunnerData runner in state.Runners)
                {
                    runner.Taken.Clear();
                }

                foreach (GitTokenData token in state.GitTokens.ToList())
                {
                    state.GitTokens.Remove(token.Id);
                }

                foreach (GitTokenData token in current.GitTokens)
                {
                    state.GitTokens.Add(token);
                }

                List<DocumentWrite> writes = [.. state.All.SelectMany(documents => documents.Changes())];
                if (writes.Count > 0)
                {
                    await database.Save(file, writes, cancellation);
                }
            },
            cancellation);
    }

    /// <inheritdoc />
    public async Task Settled(CancellationToken cancellation = default)
    {
        // What is kept is carried over by the first use of it from now on, which need not wait for anyone to come by.
        await store.Run(() => { }, cancellation);
        await upgrade.Run(cancellation);
        await DropOldNotices(cancellation);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PortalDataItem>> DataItems(CancellationToken cancellation = default)
        => store.Run(
            () => (IReadOnlyList<PortalDataItem>)[.. store.Global.Suites.Where(entry => !entry.IsOld)
                .Select(entry => new PortalDataItem { Id = entry.Id, Name = entry.Name, Groups = DataGroups.OfSuite, BackupGroup = DataGroups.Backups })
                .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)],
            cancellation);

    // What Dev kept for notices of its own, before they were the portal's, which nothing reads or deletes otherwise.
    private async Task DropOldNotices(CancellationToken cancellation)
    {
        string file = Path.Combine(portal.DataFolder, records);
        if (!File.Exists(file))
        {
            return;
        }

        Documents<JsonObject>[] old = [new("notification", item => (string)item["id"]!), new("subscription", item => (string)item["id"]!)];
        await database.Load(file, old, cancellation);
        foreach (Documents<JsonObject> documents in old)
        {
            foreach (string id in documents.Select(item => (string)item["id"]!).ToList())
            {
                documents.Remove(id);
            }
        }

        List<DocumentWrite> writes = [.. old.SelectMany(documents => documents.Changes())];
        if (writes.Count > 0)
        {
            await database.Save(file, writes, cancellation);
        }
    }
}
