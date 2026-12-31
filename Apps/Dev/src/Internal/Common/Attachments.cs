namespace Markwardt.Portal.Dev;

/// <summary>Files attached to reports, comments and prompts.</summary>
internal interface IAttachments
{
    /// <summary>Refuses files that are not the user's own uploads in the suite; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="ids">The ids.</param>
    void Check(SuiteState suite, string userId, IReadOnlyList<string> ids);

    /// <summary>Takes in an uploaded file.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="name">The name.</param>
    /// <param name="content">The contents.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<Attachment> Upload(string suiteId, string name, Stream content, Caller caller, CancellationToken cancellation = default);

    /// <summary>Refuses a file that would not be taken, before any of it arrives in parts.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="name">The name.</param>
    /// <param name="size">The size of the whole file.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The folder for its parts, and the most the caller's unfinished files may come to.</returns>
    Task<(string Folder, long Allowance)> Prepare(string suiteId, string name, long size, Caller caller, CancellationToken cancellation = default);

    /// <summary>Finds a file the caller may read.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<(string Path, string Name)> Find(string id, Caller caller, CancellationToken cancellation = default);

    /// <summary>
    /// Deletes a file its uploader took off before sending it; one something uses is left; only within
    /// <see cref="IStore.Run{T}" />.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    void Discard(string id, Caller caller);

    /// <summary>
    /// Deletes what nothing uses any more, and what was uploaded and never sent once it is nearly a day old; only
    /// within <see cref="IStore.Run{T}" />.
    /// </summary>
    /// <param name="suite">The suite.</param>
    void Sweep(SuiteState suite);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
/// <param name="limits">What may still be attached by those below Developer.</param>
/// <param name="folders">Checks for room.</param>
internal sealed class Attachments(IStore store, IGuard guard, IAccess access, TimeProvider time, IUploadLimits limits, ISuiteFolders folders) : IAttachments
{
    private readonly long largest = 100L * 1024 * 1024;
    private readonly TimeSpan abandoned = TimeSpan.FromHours(23);
    private readonly string[] images = [".png", ".jpg", ".jpeg", ".gif", ".webp"];

    /// <inheritdoc />
    public void Check(SuiteState suite, string userId, IReadOnlyList<string> ids)
    {
        if (ids.Any(id => suite.Attachments.Find(id)?.UserId != userId))
        {
            throw DevException.Missing("An attached file");
        }
    }

    /// <inheritdoc />
    public async Task<Attachment> Upload(string suiteId, string name, Stream content, Caller caller, CancellationToken cancellation = default)
    {
        PortalUser user = caller.Require();
        name = Named(name);
        (string folder, bool isLimited, long left) = await Admit(suiteId, caller, cancellation);
        Directory.CreateDirectory(folder);
        string id = Ids.New();
        string file = Path.Combine(folder, id);
        long size = 0;
        try
        {
            await using (FileStream target = File.Create(file))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellation)) > 0)
                {
                    size += read;
                    if (size > largest && !user.IsAdmin)
                    {
                        throw TooLarge();
                    }

                    if (size > left)
                    {
                        throw OverLimit();
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
                }
            }

            await store.Run(
                () =>
                {
                    SuiteState suite = guard.Suite(suiteId, caller);

                    // Others may have been uploaded meanwhile.
                    if (isLimited)
                    {
                        if (size > limits.Left(user.Id, caller.Address))
                        {
                            throw OverLimit();
                        }

                        limits.Count(user.Id, caller.Address, size);
                    }

                    suite.Attachments.Add(new() { Id = id, Name = name, Size = size, UserId = user.Id, Time = time.GetUtcNow() });
                },
                cancellation);
        }
        catch
        {
            File.Delete(file);
            throw;
        }

        return new()
        {
            Id = id,
            Name = name,
            Size = size,
            IsImage = images.Contains(Path.GetExtension(name).ToLowerInvariant()),
            Url = $"{caller.AppUrl.TrimEnd('/')}/{DevRoutes.Attachments}/{id}",
        };
    }

    /// <inheritdoc />
    public async Task<(string Folder, long Allowance)> Prepare(string suiteId, string name, long size, Caller caller, CancellationToken cancellation = default)
    {
        PortalUser user = caller.Require();
        Named(name);
        (string folder, _, long left) = await Admit(suiteId, caller, cancellation);
        if (size > largest && !user.IsAdmin)
        {
            throw TooLarge();
        }

        return size > left ? throw OverLimit() : (Path.Combine(folder, "parts"), left);
    }

    /// <inheritdoc />
    public Task<(string Path, string Name)> Find(string id, Caller caller, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                foreach (SuiteState suite in store.Suites)
                {
                    if (suite.Attachments.Find(id) is { } file && MayRead(suite, file, caller.Id))
                    {
                        return (Path.Combine(suite.AttachmentFolder, file.Id), file.Name);
                    }
                }

                throw DevException.Missing("The file");
            },
            cancellation);

    /// <inheritdoc />
    public void Discard(string id, Caller caller)
    {
        string userId = caller.Require().Id;
        SuiteState suite = store.Suites.FirstOrDefault(suite => suite.Attachments.Find(id)?.UserId == userId) ?? throw DevException.Missing("The file");
        if (!Used(suite).Contains(id))
        {
            Delete(suite, id);
        }
    }

    /// <inheritdoc />
    public void Sweep(SuiteState suite)
    {
        if (!suite.Attachments.Any())
        {
            return;
        }

        HashSet<string> used = Used(suite);
        DateTimeOffset before = time.GetUtcNow() - abandoned;
        foreach (AttachmentData file in suite.Attachments.ToList())
        {
            if (used.Contains(file.Id))
            {
                file.IsUsed = true;
            }
            else if (file.IsUsed || file.Time <= before)
            {
                Delete(suite, file.Id);
            }
        }
    }

    private string Named(string name)
    {
        name = new string([.. Path.GetFileName(name).Where(character => !char.IsControl(character) && character is not '"' and not '\\')]);
        return name.Length is 0 or > 200 ? throw new DevException("The file needs a name.") : name;
    }

    // Whether the caller may attach to the suite at all, where the files go, and how much more they may attach.
    private async Task<(string Folder, bool IsLimited, long Left)> Admit(string suiteId, Caller caller, CancellationToken cancellation = default)
    {
        PortalUser user = caller.Require();
        await folders.CheckRoom(DataGroups.Attachments, suiteId, cancellation);
        return await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(suiteId, caller);
                guard.Active(suite);
                if (!access.HasAnywhere(suite, user.Id, PermissionKeys.Report) && !access.HasAnywhere(suite, user.Id, PermissionKeys.EditPrompts))
                {
                    throw DevException.Forbidden();
                }

                bool limited = !user.IsAdmin && !access.HasAnywhere(suite, user.Id, PermissionKeys.SeeWork);
                return (suite.AttachmentFolder, limited, limited ? limits.Left(user.Id, caller.Address) : long.MaxValue);
            },
            cancellation);
    }

    private DevException TooLarge()
        => new("A file can have up to 100 MB.");

    private DevException OverLimit()
        => new("The limit of what you may attach for now is reached. Try again later.");

    private HashSet<string> Used(SuiteState suite)
        => [.. suite.Changes.SelectMany(change => change.ReportAttachmentIds
                .Concat(change.Comments.SelectMany(comment => comment.AttachmentIds))
                .Concat(change.Prepared.Concat(change.Queued).SelectMany(prompt => prompt.Files))
                .Concat(change.Retry?.Files ?? [])
                .Concat(change.Thread.SelectMany(entry => entry.AttachmentIds.Concat(entry.Quotes.SelectMany(quote => quote.AttachmentIds)))))
            .Concat(suite.Jobs.SelectMany(job => job.AttachmentIds.Concat(job.Asked.Concat(job.Joined).SelectMany(prompt => prompt.Files))))];

    private void Delete(SuiteState suite, string id)
    {
        // Where that cannot be reached, the file is kept, and tried again later.
        if (suite.AttachmentRoot is not { } folder)
        {
            return;
        }

        string file = Path.Combine(folder, id);
        suite.Attachments.Remove(id);
        store.Defer(_ =>
        {
            File.Delete(file);
            return Task.CompletedTask;
        });
    }

    private bool MayRead(SuiteState suite, AttachmentData file, string? userId)
        => !access.IsRefused(suite.Data, userId)
            && ((userId is not null && file.UserId == userId) || suite.Changes.Any(change => IsShown(suite, change, file.Id, userId)));

    // Files of a discussion go to those who see the change, and files of prompts and AI work to those who see that.
    private bool IsShown(SuiteState suite, ChangeData change, string fileId, string? userId)
    {
        ProductData? product = suite.Products.Find(change.ProductId);
        if (!access.Has(suite.Data, userId, PermissionKeys.SeeChanges, product))
        {
            return false;
        }

        return change.ReportAttachmentIds.Contains(fileId)
            || change.Comments.Any(comment => comment.AttachmentIds.Contains(fileId))
            || (access.Has(suite.Data, userId, PermissionKeys.SeeWork, product)
                && (change.Prepared.Concat(change.Queued).Any(prompt => prompt.IsSeenBy(userId) && prompt.Files.Contains(fileId))
                    || (change.Retry?.Files.Contains(fileId) ?? false)
                    || change.Thread.Any(entry => entry.AttachmentIds.Contains(fileId) || entry.Quotes.Any(quote => quote.AttachmentIds.Contains(fileId)))));
    }
}
