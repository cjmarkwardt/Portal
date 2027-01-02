namespace Markwardt.Portal.Dev;

/// <summary>What the web app asks: requests, files to and from it.</summary>
/// <param name="web">The shared handling.</param>
/// <param name="rpc">The requests.</param>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="attachments">The attached files.</param>
/// <param name="parts">Puts together files sent in parts.</param>
/// <param name="browser">Finds states of files.</param>
/// <param name="people">The users.</param>
/// <param name="worker">The worker.</param>
/// <param name="maintenance">Says when nothing is written.</param>
internal sealed class PageEndpoints(IWeb web, IRpc rpc, IStore store, IGuard guard, IAccess access, IAttachments attachments, [FromKeyedServices(DevModule.Key)] IPartUploads parts, IBrowser browser, IPeople people, IWorkerClient worker, IMaintenance maintenance) : IEndpoints
{
    private readonly long requestLimit = 4L * 1024 * 1024;
    private readonly long attachmentLimit = 101L * 1024 * 1024;
    private readonly long audioLimit = 25L * 1024 * 1024;
    private readonly string[] images = [".png", ".jpg", ".jpeg", ".gif", ".webp"];
    private readonly FileExtensionContentTypeProvider types = new();

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost(DevRoutes.Rpc + "{name}", (HttpContext context, string name) => web.Answer(context, () => Request(context, name))).AllowAnonymous();
        app.MapPost(DevRoutes.Attachments, (HttpContext context, string suite, string name, string? upload, long? offset, long? size)
            => web.Answer(context, () => Upload(context, suite, name, upload, offset, size))).AllowAnonymous();
        app.MapGet(DevRoutes.Attachments + "/{id}", (HttpContext context, string id) => web.Answer(context, () => Attachment(context, id))).AllowAnonymous();
        app.MapPost(DevRoutes.Dictation, (HttpContext context, string suite, string product) => web.Answer(context, () => Dictate(context, suite, product))).AllowAnonymous();
        app.MapGet(DevRoutes.ActionsSchema, () => Results.Stream(typeof(PageEndpoints).Assembly.GetManifestResourceStream("help/z-actions.schema.json")!, "application/schema+json")).AllowAnonymous();
        app.MapGet(DevRoutes.Zip, (HttpContext context, string product, string? line, string? release, string? change)
            => web.Answer(context, () => Zip(context, new() { ProductId = product, LineId = line, ReleaseId = release, ChangeId = change }))).AllowAnonymous();
        app.MapGet(DevRoutes.File, (HttpContext context, string product, string path, string? line, string? release, string? change)
            => web.Answer(context, () => Download(context, new() { ProductId = product, LineId = line, ReleaseId = release, ChangeId = change }, path))).AllowAnonymous();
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

    private void RequireRunning()
    {
        if (maintenance.IsOn)
        {
            throw new DevException("The portal is in maintenance. Try again shortly.", 503);
        }
    }

    private async Task<IResult> Upload(HttpContext context, string suiteId, string name, string? upload, long? offset, long? size)
    {
        web.RequireOwnPage(context);
        RequireRunning();
        Caller caller = web.Caller(context);

        // A portal admin has no limit on a file's size.
        web.Allow(context, upload is not null ? PartUpload.LargestPart : caller.User?.IsAdmin == true ? long.MaxValue : attachmentLimit);
        await people.Refresh(caller.User, context.RequestAborted);
        if (upload is null)
        {
            return Results.Json(await attachments.Upload(suiteId, name, context.Request.Body, caller, context.RequestAborted), DevJson.Options);
        }

        (string folder, long allowance) = await attachments.Prepare(suiteId, name, size ?? 0, caller, context.RequestAborted);
        PartTaken<Attachment> taken = await parts.Take(
            new()
            {
                Folder = folder,
                Owner = caller.Require().Id,
                Also = caller.Address is { } address ? [address] : [],
                Id = upload,
                Size = size ?? 0,
                Offset = offset ?? -1,
                Allowance = allowance,
            },
            context.Request.Body,
            context.Request.ContentLength,
            (path, token) => attachments.Take(suiteId, name, path, caller, token),
            context.RequestAborted);
        return taken.Answer is { } attachment
            ? Results.Json(attachment, DevJson.Options)
            : Results.Json(new PartReceived { Received = taken.Received ?? 0 }, DevJson.Options);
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

    private async Task<IResult> Dictate(HttpContext context, string suiteId, string productId)
    {
        web.RequireOwnPage(context);
        RequireRunning();
        web.Allow(context, audioLimit);
        Caller caller = web.Caller(context);
        string userId = caller.Require().Id;
        await people.Refresh(caller.User, context.RequestAborted);
        string folder = await store.Run(
            () =>
            {
                SuiteState suite = guard.Suite(suiteId, caller);
                ProductData product = suite.Products.Find(productId) ?? throw DevException.Missing("The product");
                return access.Has(suite.Data, userId, PermissionKeys.Dictate, product)
                    ? Path.Combine(suite.Location, "dictation")
                    : throw DevException.Forbidden("Dictation is for developers.");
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
        RequireRunning();
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        Browsed found = await store.Run(() => browser.Find(target, caller), context.RequestAborted);

        // Sent as it is made, so that nothing of it is written here or held in memory.
        Stream content = await worker.Zip(new() { Suite = found.Suite, Tree = found.Tree }, context.RequestAborted);
        return Results.Stream(content, "application/zip", found.Name + ".zip");
    }

    private async Task<IResult> Download(HttpContext context, FileTarget target, string path)
    {
        RequireRunning();
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        Browsed found = await store.Run(() => browser.Find(target, caller), context.RequestAborted);
        if (!Paths.IsSafe(path))
        {
            throw new DevException("That is not a path of the product.");
        }

        Stream content = await worker.Download(new() { Suite = found.Suite, Tree = found.Tree, Path = path }, context.RequestAborted);

        // What people wrote, which a browser must save and never take for a page of Dev.
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Stream(content, "application/octet-stream", path[(path.LastIndexOf('/') + 1)..]);
    }
}
