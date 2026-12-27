namespace Markwardt.Portal.Dev;

/// <summary>What the web app asks: requests, files to and from it.</summary>
/// <param name="web">The shared handling.</param>
/// <param name="rpc">The requests.</param>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="attachments">The attached files.</param>
/// <param name="browser">Finds states of files.</param>
/// <param name="actions">The runs.</param>
/// <param name="people">The users.</param>
/// <param name="worker">The worker.</param>
internal sealed class PageEndpoints(IWeb web, IRpc rpc, IStore store, IGuard guard, IAccess access, IAttachments attachments, IBrowser browser, IActions actions, IPeople people, IWorkerClient worker) : IEndpoints
{
    private readonly long requestLimit = 4L * 1024 * 1024;
    private readonly long attachmentLimit = 101L * 1024 * 1024;
    private readonly long audioLimit = 25L * 1024 * 1024;
    private readonly string[] images = [".png", ".jpg", ".jpeg", ".gif", ".webp"];
    private readonly FileExtensionContentTypeProvider types = new();

    /// <inheritdoc />
    public void Map(WebApplication app)
    {
        app.MapPost(DevRoutes.Rpc + "{name}", (HttpContext context, string name) => web.Answer(context, () => Request(context, name))).AllowAnonymous();
        app.MapPost(DevRoutes.Attachments, (HttpContext context, string suite, string name) => web.Answer(context, () => Upload(context, suite, name))).AllowAnonymous();
        app.MapGet(DevRoutes.Attachments + "/{id}", (HttpContext context, string id) => web.Answer(context, () => Attachment(context, id))).AllowAnonymous();
        app.MapPost(DevRoutes.Dictation, (HttpContext context, string suite) => web.Answer(context, () => Dictate(context, suite))).AllowAnonymous();
        app.MapGet(DevRoutes.Zip, (HttpContext context, string product, string? line, string? release, string? change)
            => web.Answer(context, () => Zip(context, new() { ProductId = product, LineId = line, ReleaseId = release, ChangeId = change }))).AllowAnonymous();
        app.MapGet("api/runs/{id}/files/{name}", (HttpContext context, string id, string name) => web.Answer(context, () => RunFile(context, id, name))).AllowAnonymous();
    }

    private async Task<IResult> Request(HttpContext context, string name)
    {
        web.RequireOwnPage(context);
        if (!context.Request.HasJsonContentType())
        {
            throw new DevException("A request is sent as JSON.", StatusCodes.Status415UnsupportedMediaType);
        }

        web.Allow(context, requestLimit);
        using StreamReader reader = new(context.Request.Body, Encoding.UTF8);
        string json = await reader.ReadToEndAsync(context.RequestAborted);
        object response = await rpc.Handle(name, json, web.Caller(context), context.RequestAborted);
        return Results.Json<object>(response, DevJson.Options);
    }

    private async Task<IResult> Upload(HttpContext context, string suiteId, string name)
    {
        web.RequireOwnPage(context);
        web.Allow(context, attachmentLimit);
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        return Results.Json(await attachments.Upload(suiteId, name, context.Request.Body, caller, context.RequestAborted), DevJson.Options);
    }

    private async Task<IResult> Attachment(HttpContext context, string id)
    {
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        (string path, string name) = await attachments.Find(id, caller, context.RequestAborted);
        if (!File.Exists(path))
        {
            throw DevException.Missing("The file");
        }

        // What was attached is someone's upload: a picture may be shown, anything else only saved, and nothing runs.
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return images.Contains(Path.GetExtension(name).ToLowerInvariant()) && types.TryGetContentType(name, out string? type)
            ? Results.File(path, type)
            : Results.File(path, "application/octet-stream", name);
    }

    private async Task<IResult> Dictate(HttpContext context, string suiteId)
    {
        web.RequireOwnPage(context);
        web.Allow(context, audioLimit);
        Caller caller = web.Caller(context);
        string userId = caller.Require().Id;
        await people.Refresh(caller.User, context.RequestAborted);
        string folder = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(suiteId, caller);
                if (!store.Global.Meta.Settings.DictationEnabled)
                {
                    throw new DevException("Dictation is turned off.");
                }

                return new[] { PermissionKeys.Report, PermissionKeys.RunAi, PermissionKeys.EditPrompts }.Any(key => access.HasAnywhere(suite, userId, key))
                    ? Path.Combine(suite.Location, "dictation")
                    : throw DevException.Forbidden();
            },
            context.RequestAborted);
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, Ids.New());
        try
        {
            await using (FileStream target = File.Create(file))
            {
                await context.Request.Body.CopyToAsync(target, context.RequestAborted);
                if (target.Length > audioLimit)
                {
                    throw new DevException("The recording is too long.");
                }
            }

            return Results.Json(await worker.Send(new Transcribe { AudioPath = file }, context.RequestAborted), DevJson.Options);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private async Task<IResult> Zip(HttpContext context, FileTarget target)
    {
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        Browsed found = await store.Run(() => browser.Find(target, caller), context.RequestAborted);
        string folder = Path.Combine(found.Suite.Location, "zips");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, Ids.New() + ".zip");
        try
        {
            await worker.Send(new ZipTree { Suite = found.Suite, Tree = found.Tree, Destination = file }, context.RequestAborted);

            // The file goes once it has been read.
            FileStream content = new(file, FileMode.Open, FileAccess.Read, FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            return Results.File(content, "application/zip", found.Name + ".zip");
        }
        catch
        {
            File.Delete(file);
            throw;
        }
    }

    private async Task<IResult> RunFile(HttpContext context, string runId, string name)
    {
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        string path = await store.Run(
            () =>
            {
                foreach (SuiteState suite in store.Suites)
                {
                    if (suite.Runs.Find(runId) is { } run && actions.MaySee(suite, run, caller.Id) && run.Files.Any(file => file.Name == name))
                    {
                        return Path.Combine(actions.Folder(suite, run.Id), name);
                    }
                }

                throw DevException.Missing("The file");
            },
            context.RequestAborted);
        return File.Exists(path) && new FileInfo(path).LinkTarget is null ? Results.File(path, "application/octet-stream", name) : throw DevException.Missing("The file");
    }
}
