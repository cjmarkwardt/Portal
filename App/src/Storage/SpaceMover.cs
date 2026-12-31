namespace Markwardt.Portal;

/// <summary>
/// Gives Spaces to data groups and items, moving what is already there: it is copied, checked byte by byte, and only
/// then deleted from where it was. A move that fails or is cut off leaves the data where it was.
/// </summary>
internal interface ISpaceMover
{
    /// <summary>Gets a value indicating whether a move is under way.</summary>
    bool IsMoving { get; }

    /// <summary>Gets why the last move did not go through, or what it left behind.</summary>
    Task<string?> Failure(CancellationToken cancellation = default);

    /// <summary>Gives a Space, or none, to groups of a module, or to one item of each.</summary>
    /// <returns>Whether data is now moving, which goes on by itself.</returns>
    /// <exception cref="PortalException">It cannot be done.</exception>
    Task<bool> Assign(string app, IReadOnlyList<string> groups, string item, string space, CancellationToken cancellation = default);

    /// <summary>Undoes or finishes what was cut off, such as by a restart, and clears what could not be cleared before.</summary>
    Task Recover(CancellationToken cancellation = default);

    /// <summary>Waits for the move under way.</summary>
    Task Wait();
}

/// <inheritdoc />
internal sealed class SpaceMover(
    ISpaces spaces,
    IFileTree tree,
    IDrives drives,
    IStorageGate gate,
    IMaintenance maintenance,
    ISettingsStore settings,
    IDeletionList deletions,
    IHostApplicationLifetime lifetime,
    PortalConfig config,
    ILogger<SpaceMover> logger) : ISpaceMover
{
    private readonly string journalSetting = "spaces.move";
    private readonly string leftoverSetting = "spaces.leftovers";
    private readonly string failureSetting = "spaces.move.failure";
    private volatile Task running = Task.CompletedTask;

    /// <inheritdoc />
    public bool IsMoving => !running.IsCompleted;

    /// <inheritdoc />
    public Task<string?> Failure(CancellationToken cancellation = default)
        => settings.Get(failureSetting, cancellation);

    /// <inheritdoc />
    public Task Wait()
        => running;

    /// <inheritdoc />
    public async Task<bool> Assign(string app, IReadOnlyList<string> groups, string item, string space, CancellationToken cancellation = default)
    {
        IDisposable turn = gate.TryEnter("moving data") ?? throw new PortalException($"The portal is busy {gate.Busy}. Try again in a moment.");
        bool started = false;
        try
        {
            if (space.Length > 0)
            {
                Space target = spaces.Find(space) ?? throw new PortalException("There is no such Space.");
                if (!spaces.IsReachable(target))
                {
                    throw new PortalException($"The Space {target.Name} cannot be reached.");
                }
            }

            List<MoveChoice> choices = [];
            List<MovePart> parts = [];
            foreach (string group in groups.Distinct())
            {
                SpaceKey key = new(app, group, item);
                DataGroup declared = spaces.Groups.FirstOrDefault(other => other.App == app && other.Id == group) ?? throw new PortalException("There is no such data.");
                if (item.Length > 0 && space.Length > 0 && declared.IsOptional && spaces.Of(key with { Item = string.Empty }) is null)
                {
                    throw new PortalException($"Give {declared.Name} a Space first.");
                }

                choices.Add(new MoveChoice { Key = key, Space = space });
                if (Plan(key, declared, space) is { } part)
                {
                    parts.Add(part);
                }
            }

            if (parts.Count == 0)
            {
                await spaces.Choose([.. choices.Select(choice => (choice.Key, choice.Space))], cancellation: cancellation);
                await Kept(choices, cancellation);
                return false;
            }

            if (!maintenance.IsOn)
            {
                throw new PortalException("Turn on maintenance mode to move data.");
            }

            await CheckTargets(parts, cancellation);
            MoveJournal journal = new() { Id = Secrets.New()[..16], Phase = MoveJournal.Copying, Parts = parts, Choices = choices };
            await settings.Set(failureSetting, null, cancellation);
            await Save(journal, cancellation);
            spaces.Hold([.. choices.Select(choice => choice.Key)]);
            running = Task.Run(
                async () =>
                {
                    using (turn)
                    {
                        await Run(journal, lifetime.ApplicationStopping);
                    }
                },
                CancellationToken.None);
            started = true;
            return true;
        }
        finally
        {
            if (!started)
            {
                turn.Dispose();
            }
        }
    }

    /// <inheritdoc />
    public async Task Recover(CancellationToken cancellation = default)
    {
        using IDisposable turn = await gate.Enter("clearing up a move", cancellation);
        if (await Read(cancellation) is { } journal)
        {
            logger.LogWarning("A move of data was cut off while it was in its {Phase} phase.", journal.Phase);
            if (journal.Phase != MoveJournal.Cleaning)
            {
                await settings.Set(failureSetting, "A move was interrupted, so the data is where it was.", cancellation);
            }

            await Settle(journal, cancellation);
        }

        List<MoveJournal> leftovers = await Leftovers(cancellation);
        foreach (MoveJournal leftover in leftovers.ToList())
        {
            if (Clear(leftover) is { } stayed)
            {
                leftovers.Remove(leftover);
                await Forget(leftover, stayed, cancellation);
            }
        }

        await SaveLeftovers(leftovers, cancellation);
    }

    // What has to be copied so that a key is in its new Space, or null when nothing has to.
    private MovePart? Plan(SpaceKey key, DataGroup group, string choice)
    {
        Space? before = spaces.Of(key);
        Space? after = choice.Length > 0 ? spaces.Find(choice)
            : key.Item.Length > 0 ? spaces.Of(key with { Item = string.Empty })
            : group.IsOptional ? null : spaces.Find(PortalData.DefaultSpace);
        if (before is null || before.Id == after?.Id)
        {
            return null;
        }

        if (!spaces.IsReachable(before))
        {
            throw new PortalException($"The Space {before.Name} cannot be reached, so what is in it cannot be moved.");
        }

        string from = spaces.GroupFolder(before, key.App, key.Group);
        List<string> names = [];
        if (key.Item.Length > 0)
        {
            if (Exists(Path.Combine(from, key.Item)))
            {
                names.Add(key.Item);
            }
        }
        else if (Directory.Exists(from))
        {
            // An item that was given this very Space stays, whatever the group does.
            HashSet<string> staying = [.. spaces.ChosenItems(key.App, key.Group).Where(item => spaces.Choice(key with { Item = item }) == before.Id)];
            names = [.. Directory.EnumerateFileSystemEntries(from, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false })
                .Select(path => Path.GetFileName(path))
                .Where(name => !staying.Contains(name) && !name.StartsWith(".moving-", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)];
        }

        if (!names.Any(name => tree.HasFiles(Path.Combine(from, name))))
        {
            return null;
        }

        return after is null
            ? throw new PortalException($"{group.Name} holds data, so give it another Space rather than none.")
            : new MovePart { From = from, To = spaces.GroupFolder(after, key.App, key.Group), Names = names };
    }

    // Nothing is ever written over, and there has to be room.
    private async Task CheckTargets(IReadOnlyList<MovePart> parts, CancellationToken cancellation)
    {
        Dictionary<string, (long Size, string Folder)> needed = [];
        foreach (MovePart part in parts)
        {
            if (part.Names.FirstOrDefault(name => tree.HasFiles(Path.Combine(part.To, name))) is { } taken)
            {
                throw new PortalException($"{Path.Combine(part.To, taken)} is already there. Move it away first.");
            }

            string present = part.To;
            while (!Directory.Exists(present))
            {
                present = Path.GetDirectoryName(present)!;
            }

            long size = await tree.Size([.. part.Names.Select(name => Path.Combine(part.From, name))], cancellation);
            string device = drives.Device(present);
            needed[device] = (needed.GetValueOrDefault(device).Size + size, present);
        }

        foreach ((long size, string folder) in needed.Values)
        {
            if (drives.Free(folder) - size < spaces.Minimum * 1024L * 1024 * 1024)
            {
                throw new PortalException($"There is not enough room: the data takes {size / (1024 * 1024)} MB and {spaces.Minimum} GB has to stay free.");
            }
        }
    }

    private async Task Run(MoveJournal journal, CancellationToken cancellation)
    {
        try
        {
            Dictionary<int, IReadOnlyList<FileRecord>> records = [];
            for (int index = 0; index < journal.Parts.Count; index++)
            {
                MovePart part = journal.Parts[index];

                // Writing where a drive is not mounted would put the data under its mount point.
                Require(part.To);
                UnixFileMode own = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
                Directory.CreateDirectory(Path.GetDirectoryName(part.To)!, own);
                Directory.CreateDirectory(part.To, own);
                string staging = Path.Combine(part.To, journal.Staging);
                Directory.CreateDirectory(staging, own);
                await tree.Copy([.. part.Names.Select(name => Path.Combine(part.From, name))], staging, cancellation);
                records[index] = await tree.Verify(part.From, staging, part.Names, cancellation);
                Require(part.To);
            }

            await SaveRecords(journal, records, cancellation);
            journal = journal with { Phase = MoveJournal.Placing };
            await Save(journal, cancellation);
            foreach (MovePart part in journal.Parts)
            {
                foreach (string name in part.Names)
                {
                    string target = Path.Combine(part.To, name);

                    // A lookup may have left an empty folder where it goes.
                    tree.RemoveEmpty(target);
                    if (Exists(target))
                    {
                        throw new IOException($"{target} appeared while the data was copied.");
                    }

                    Rename(Path.Combine(part.To, journal.Staging, name), target);
                }

                Directory.Delete(Path.Combine(part.To, journal.Staging));
            }

            // In one with the note that the old data may go, so that exactly one of the two is ever the data.
            MoveJournal cleaning = journal with { Phase = MoveJournal.Cleaning };
            await spaces.Choose(
                [.. cleaning.Choices.Select(choice => (choice.Key, choice.Space))],
                [("INSERT INTO settings(name, value) VALUES($name, $value) ON CONFLICT(name) DO UPDATE SET value = excluded.value", [("$name", journalSetting), ("$value", JsonSerializer.Serialize(cleaning))])],
                cancellation);
            journal = cleaning;
            await Settle(journal, cancellation);
            await Kept(journal.Choices, cancellation);
            logger.LogInformation("Data was moved.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // The portal is stopping: the journal has it cleared up when it starts again.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "A move of data failed.");
            try
            {
                if (journal.Phase == MoveJournal.Cleaning)
                {
                    await settings.Set(failureSetting, $"The data was moved, but the old copy could not all be deleted: {exception.Message}", CancellationToken.None);
                }
                else
                {
                    await settings.Set(failureSetting, $"The data was not moved and is where it was: {exception.Message}", CancellationToken.None);
                }

                await Settle(journal, CancellationToken.None);
            }
            catch (Exception failure)
            {
                logger.LogError(failure, "Clearing up after a failed move failed; it is tried again.");
            }
        }
        finally
        {
            spaces.Release();
        }
    }

    // Deletes what a move left that is not the data, and ends its journal; what cannot be reached is kept for later.
    private async Task Settle(MoveJournal journal, CancellationToken cancellation)
    {
        int? stayed = null;
        try
        {
            stayed = Clear(journal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "A move could not be cleared up yet.");
        }

        if (stayed is null)
        {
            List<MoveJournal> leftovers = await Leftovers(cancellation);
            leftovers.Add(journal);
            await SaveLeftovers(leftovers, cancellation);
            await settings.Set(journalSetting, null, cancellation);
            return;
        }

        await settings.Set(journalSetting, null, cancellation);
        await Forget(journal, stayed.Value, cancellation);
    }

    // Returns how much stayed of what was to go, or null when a folder cannot be reached.
    private int? Clear(MoveJournal journal)
    {
        bool cleaning = journal.Phase == MoveJournal.Cleaning;

        // Nothing old is deleted while the new cannot be seen.
        if (journal.Parts.Any(part => !IsThere(part.To) || (cleaning && !IsThere(part.From))))
        {
            return null;
        }

        IReadOnlyDictionary<int, IReadOnlyList<FileRecord>> records = journal.Phase == MoveJournal.Copying ? new Dictionary<int, IReadOnlyList<FileRecord>>() : ReadRecords(journal);
        int stayed = 0;
        for (int index = 0; index < journal.Parts.Count; index++)
        {
            MovePart part = journal.Parts[index];
            string staging = Path.Combine(part.To, journal.Staging);
            if (cleaning)
            {
                tree.DeleteRecorded(part.From, [.. records[index].Where(record => !IsData(journal, part.From, record))]);

                // What changed or was added since the copy was checked is still there.
                stayed += part.Names.Count(name => tree.HasFiles(Path.Combine(part.From, name)) && !IsData(journal, part.From, new FileRecord { Path = name }));
                continue;
            }

            // The staging folder is named after this move and holds nothing but its copies.
            if (Directory.Exists(staging))
            {
                tree.Delete(staging);
            }

            if (journal.Phase == MoveJournal.Placing)
            {
                // What had been put in place: it was not there before, and only what matches the copy goes.
                tree.DeleteRecorded(part.To, [.. records[index].Where(record => !IsData(journal, part.To, record))]);
            }
        }

        return stayed;
    }

    // What was left over may have been made the data again by a move since, and is then not an old copy of anything.
    private bool IsData(MoveJournal journal, string folder, FileRecord record)
    {
        string name = record.Path.Split('/')[0];
        return journal.Choices.Select(choice => choice.Key with { Item = string.Empty }).Any(group =>
        {
            Space? now = spaces.Choice(group with { Item = name }) is { Length: > 0 } own ? spaces.Find(own) : spaces.Of(group);
            return now is not null && spaces.GroupFolder(now, group.App, group.Group) == folder;
        });
    }

    private async Task Forget(MoveJournal journal, int stayed, CancellationToken cancellation)
    {
        if (stayed > 0 && journal.Phase == MoveJournal.Cleaning)
        {
            string from = string.Join(", ", journal.Parts.Select(part => part.From).Distinct());
            await settings.Set(failureSetting, $"The data was moved. Files changed or added meanwhile were left in {from}.", cancellation);
        }

        if (File.Exists(Records(journal)))
        {
            File.Delete(Records(journal));
        }
    }

    private void Require(string folder)
    {
        if (!IsThere(folder))
        {
            throw new IOException($"The drive of {folder} cannot be reached.");
        }
    }

    // A folder of a Space that is away looks empty or missing: nothing is concluded from that.
    private bool IsThere(string folder)
        => spaces.All.Any(space => folder.StartsWith($"{space.Path}/", StringComparison.Ordinal) && spaces.IsReachable(space));

    private string Records(MoveJournal journal)
        => Path.Combine(config.DataFolder, "moves", $"{journal.Id}.json");

    private async Task SaveRecords(MoveJournal journal, IReadOnlyDictionary<int, IReadOnlyList<FileRecord>> records, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Records(journal))!);
        await using FileStream stream = File.Create(Records(journal));
        await JsonSerializer.SerializeAsync(stream, records, cancellationToken: cancellation);
        await stream.FlushAsync(cancellation);
        stream.Flush(true);
    }

    private IReadOnlyDictionary<int, IReadOnlyList<FileRecord>> ReadRecords(MoveJournal journal)
    {
        using FileStream stream = File.OpenRead(Records(journal));
        return JsonSerializer.Deserialize<Dictionary<int, IReadOnlyList<FileRecord>>>(stream)!;
    }

    private async Task Save(MoveJournal journal, CancellationToken cancellation)
        => await settings.Set(journalSetting, JsonSerializer.Serialize(journal), cancellation);

    private async Task<MoveJournal?> Read(CancellationToken cancellation)
        => await settings.Get(journalSetting, cancellation) is { } saved ? JsonSerializer.Deserialize<MoveJournal>(saved) : null;

    private async Task<List<MoveJournal>> Leftovers(CancellationToken cancellation)
        => await settings.Get(leftoverSetting, cancellation) is { } saved ? JsonSerializer.Deserialize<List<MoveJournal>>(saved)! : [];

    private async Task SaveLeftovers(IReadOnlyList<MoveJournal> leftovers, CancellationToken cancellation)
        => await settings.Set(leftoverSetting, leftovers.Count == 0 ? null : JsonSerializer.Serialize(leftovers), cancellation);

    // The list of deleted accounts is kept beside the backups, wherever they are now.
    private async Task Kept(IReadOnlyList<MoveChoice> choices, CancellationToken cancellation)
    {
        SpaceKey backups = new(PortalData.App, PortalData.Backups);
        if (choices.Any(choice => choice.Key == backups) && spaces.Of(backups) is { } space && spaces.IsReachable(space))
        {
            UnixFileMode own = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            string folder = spaces.GroupFolder(space, backups.App, backups.Group);
            Directory.CreateDirectory(Path.GetDirectoryName(folder)!, own);
            Directory.CreateDirectory(folder, own);
            await deletions.KeepCopy(folder, cancellation);
        }
    }

    private bool Exists(string path)
        => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private void Rename(string from, string to)
    {
        if (new FileInfo(from).LinkTarget is null && Directory.Exists(from))
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }
    }
}
