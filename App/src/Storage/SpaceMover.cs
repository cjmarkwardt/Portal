namespace Markwardt.Portal;

/// <summary>
/// Gives Spaces to data groups and items, moving what is already there: within a drive it is renamed, and to another it
/// is copied, checked, and only then deleted from where it was. A move that fails or is cut off leaves the data where
/// it was.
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
    private readonly JsonSerializerOptions compact = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };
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
                    string present = Present(part.To);
                    parts.Add(part with { IsRenamed = part.Names.All(name => drives.CanRename(Path.Combine(part.From, name), present)) });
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
            if (await TryClear(leftover, cancellation) is { } stayed)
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

    // The folder itself, or the nearest one above it that is there.
    private string Present(string folder)
    {
        while (!Directory.Exists(folder))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }

    // Nothing is ever written over, and there has to be room.
    private async Task CheckTargets(IReadOnlyList<MovePart> parts, CancellationToken cancellation)
    {
        foreach (MovePart part in parts)
        {
            if (part.Names.FirstOrDefault(name => tree.HasFiles(Path.Combine(part.To, name))) is { } taken)
            {
                throw new PortalException($"{Path.Combine(part.To, taken)} is already there. Move it away first.");
            }
        }

        await CheckRoom(parts, cancellation);
    }

    // What is renamed takes no room.
    private async Task CheckRoom(IReadOnlyList<MovePart> parts, CancellationToken cancellation)
    {
        Dictionary<string, (long Size, string Folder)> needed = [];
        foreach (MovePart part in parts.Where(part => !part.IsRenamed))
        {
            string present = Present(part.To);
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
            await Copy(journal, cancellation);
            journal = journal with { Phase = MoveJournal.Placing };
            await Save(journal, cancellation);
            while (Place(journal) is { } crossing)
            {
                // Mounts can lie between folders of one device. What was done is undone, and that part is copied instead.
                if (await Clear(journal, cancellation) is null)
                {
                    throw new IOException($"{crossing.From} cannot be renamed to {crossing.To}.");
                }

                journal = journal with { Phase = MoveJournal.Copying, Parts = [.. journal.Parts.Select(part => part == crossing ? part with { IsRenamed = false } : part)] };
                await Save(journal, cancellation);
                await CheckRoom(journal.Parts, cancellation);
                await Copy(journal, cancellation);
                journal = journal with { Phase = MoveJournal.Placing };
                await Save(journal, cancellation);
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
                // How far it is, is what was last saved; nothing is once the old data was dealt with.
                MoveJournal? saved = await Read(CancellationToken.None);
                string problem = saved is null || saved.Phase == MoveJournal.Cleaning
                    ? $"The data was moved, but not all could be finished: {exception.Message}"
                    : $"The data was not moved and is where it was: {exception.Message}";
                await settings.Set(failureSetting, problem, CancellationToken.None);
                if (saved is not null)
                {
                    await Settle(saved, CancellationToken.None);
                }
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

    // Makes checked copies beside their places of what is not renamed.
    private async Task Copy(MoveJournal journal, CancellationToken cancellation)
    {
        for (int index = 0; index < journal.Parts.Count; index++)
        {
            MovePart part = journal.Parts[index];

            // Writing where a drive is not mounted would put the data under its mount point.
            Require(part.To);
            UnixFileMode own = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Directory.CreateDirectory(Path.GetDirectoryName(part.To)!, own);
            Directory.CreateDirectory(part.To, own);
            if (part.IsRenamed)
            {
                continue;
            }

            string staging = Path.Combine(part.To, journal.Staging);
            Directory.CreateDirectory(staging, own);
            await SaveRecords(journal, index, tree.CopyRecorded(part.From, staging, part.Names, cancellation), cancellation);
            await tree.Verify(staging, ReadRecords(journal, index, cancellation), cancellation);
            Require(part.To);
        }
    }

    // Puts everything in its place, or returns a part that turns out to have to be copied.
    private MovePart? Place(MoveJournal journal)
    {
        foreach (MovePart part in journal.Parts.OrderByDescending(part => part.IsRenamed))
        {
            Require(part.To);
            string staging = Path.Combine(part.To, journal.Staging);
            foreach (string name in part.Names)
            {
                string target = Path.Combine(part.To, name);

                // A lookup may have left an empty folder where it goes.
                tree.RemoveEmpty(target);
                if (Exists(target))
                {
                    throw new IOException($"{target} appeared while the data was moved.");
                }

                if (!tree.Rename(Path.Combine(part.IsRenamed ? part.From : staging, name), target))
                {
                    return part.IsRenamed ? part : throw new IOException($"{target} is on another drive than {part.To}.");
                }
            }

            if (!part.IsRenamed)
            {
                Directory.Delete(staging);
            }

            // What is noted next must not reach its drive before this does.
            tree.Flush(part.To);
        }

        return null;
    }

    // Deletes what a move left that is not the data, and ends its journal; what cannot be reached is kept for later.
    private async Task Settle(MoveJournal journal, CancellationToken cancellation)
    {
        int? stayed = await TryClear(journal, cancellation);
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

    private async Task<int?> TryClear(MoveJournal journal, CancellationToken cancellation)
    {
        try
        {
            return await Clear(journal, cancellation);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "A move could not be cleared up yet.");
            return null;
        }
    }

    // Returns how much stayed of what was to go, or null when a folder cannot be reached.
    private async Task<int?> Clear(MoveJournal journal, CancellationToken cancellation)
    {
        // Nothing old is deleted while the new cannot be seen.
        if (!journal.Parts.All(part => IsClearable(journal, part)))
        {
            return null;
        }

        int stayed = 0;
        for (int index = 0; index < journal.Parts.Count; index++)
        {
            MovePart part = journal.Parts[index];
            if (journal.Phase == MoveJournal.Cleaning)
            {
                if (!part.IsRenamed)
                {
                    await tree.DeleteRecorded(part.From, ReadRecords(journal, index, cancellation).Where(record => !IsData(journal, part.From, record)), cancellation);
                }

                // What changed or was added since the copy was checked is still there.
                stayed += part.Names.Count(name => tree.HasFiles(Path.Combine(part.From, name)) && !IsData(journal, part.From, new FileRecord { Path = name }));
                continue;
            }

            if (part.IsRenamed)
            {
                if (journal.Phase == MoveJournal.Placing)
                {
                    PutBack(journal, part);
                }

                continue;
            }

            // The staging folder is named after this move and holds nothing but its copies.
            string staging = Path.Combine(part.To, journal.Staging);
            if (Directory.Exists(staging))
            {
                tree.Delete(staging);
            }

            if (journal.Phase == MoveJournal.Placing)
            {
                // What had been put in place: it was not there before, and only what matches the copy goes.
                await tree.DeleteRecorded(part.To, ReadRecords(journal, index, cancellation).Where(record => !IsData(journal, part.To, record)), cancellation);
            }
        }

        return stayed;
    }

    // Whether what there is to clear of a part can be seen. What was renamed is in one of its two places.
    private bool IsClearable(MoveJournal journal, MovePart part)
        => part.IsRenamed
            ? journal.Phase != MoveJournal.Placing || (IsThere(part.From) && (IsThere(part.To) || Directory.Exists(part.To)))
            : IsThere(part.To) && (journal.Phase != MoveJournal.Cleaning || IsThere(part.From));

    // Renames back what had been renamed.
    private void PutBack(MoveJournal journal, MovePart part)
    {
        foreach (string name in part.Names)
        {
            string from = Path.Combine(part.From, name);
            string to = Path.Combine(part.To, name);
            if (!Exists(to) || IsData(journal, part.To, new FileRecord { Path = name }))
            {
                continue;
            }

            // Whatever is at the target is then not from here.
            if (tree.HasFiles(from))
            {
                if (tree.HasFiles(to))
                {
                    logger.LogWarning("{To} was left as it is, since {From} is there too.", to, from);
                }

                continue;
            }

            tree.RemoveEmpty(from);
            if (!tree.Rename(to, from))
            {
                throw new IOException($"{to} cannot be renamed back to {from}.");
            }
        }

        tree.Flush(part.From);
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

        foreach (string path in journal.Parts.Select((_, index) => Records(journal, index)).Append(OldRecords(journal)).Where(File.Exists))
        {
            File.Delete(path);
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

    private string Records(MoveJournal journal, int part)
        => Path.Combine(config.DataFolder, "moves", $"{journal.Id}-{part}.jsonl");

    // Where versions of the portal before this one kept the records of all parts, in one document.
    private string OldRecords(MoveJournal journal)
        => Path.Combine(config.DataFolder, "moves", $"{journal.Id}.json");

    // One record a line, each written and read by itself, as there can be very many.
    private async Task SaveRecords(MoveJournal journal, int part, IAsyncEnumerable<FileRecord> records, CancellationToken cancellation)
    {
        string path = Records(journal, part);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using FileStream stream = File.Create(path);
        await using StreamWriter writer = new(stream);
        await foreach (FileRecord record in records.WithCancellation(cancellation))
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(record, compact).AsMemory(), cancellation);
        }

        await writer.FlushAsync(cancellation);
        stream.Flush(true);
    }

    private IAsyncEnumerable<FileRecord> ReadRecords(MoveJournal journal, int part, CancellationToken cancellation)
    {
        string old = OldRecords(journal);
        if (File.Exists(old))
        {
            using FileStream stream = File.OpenRead(old);
            return JsonSerializer.Deserialize<Dictionary<int, IReadOnlyList<FileRecord>>>(stream)![part].OrderByDescending(record => record.Path.Length).ToAsyncEnumerable();
        }

        return File.ReadLinesAsync(Records(journal, part), cancellation).Select(line => JsonSerializer.Deserialize<FileRecord>(line, compact)!);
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
}
