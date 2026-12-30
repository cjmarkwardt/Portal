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

    /// <summary>Finds a file the caller may read.</summary>
    /// <param name="id">The id.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<(string Path, string Name)> Find(string id, Caller caller, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
internal sealed class Attachments(IStore store, IGuard guard, IAccess access, TimeProvider time) : IAttachments
{
    private readonly long limit = 100L * 1024 * 1024;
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
        name = new string([.. Path.GetFileName(name).Where(character => !char.IsControl(character) && character is not '"' and not '\\')]);
        if (name.Length is 0 or > 200)
        {
            throw new DevException("The file needs a name.");
        }

        string folder = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(suiteId, caller);
                guard.Active(suite);
                return access.HasAnywhere(suite, user.Id, PermissionKeys.Report) || access.HasAnywhere(suite, user.Id, PermissionKeys.EditPrompts)
                    ? Path.Combine(suite.Location, "attachments")
                    : throw DevException.Forbidden();
            },
            cancellation);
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
                    if (size > limit)
                    {
                        throw new DevException("A file can have up to 100 MB.");
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
                }
            }

            await store.Run(() => guard.Suite(suiteId, caller).Attachments.Add(new() { Id = id, Name = name, Size = size, UserId = user.Id, Time = time.GetUtcNow() }), cancellation);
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
    public Task<(string Path, string Name)> Find(string id, Caller caller, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                foreach (SuiteState suite in store.Suites)
                {
                    if (suite.Attachments.Find(id) is { } file && MayRead(suite, file, caller.Id))
                    {
                        return (Path.Combine(suite.Location, "attachments", file.Id), file.Name);
                    }
                }

                throw DevException.Missing("The file");
            },
            cancellation);

    private bool MayRead(SuiteState suite, AttachmentData file, string? userId)
        => !access.IsRefused(suite.Data, userId)
            && ((userId is not null && file.UserId == userId) || suite.Changes.Any(change => access.Has(suite.Data, userId, PermissionKeys.SeeChanges, suite.Products.Find(change.ProductId))
                && (change.ReportAttachmentIds.Contains(file.Id)
                    || change.Comments.Any(comment => comment.AttachmentIds.Contains(file.Id))
                    || change.Prepared.Concat(change.Queued).Any(prompt => prompt.AttachmentIds.Contains(file.Id))
                    || change.Thread.Any(entry => entry.AttachmentIds.Contains(file.Id)))));
}
