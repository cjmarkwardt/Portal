namespace Markwardt.Portal.Dev;

/// <summary>The public release API: open to anyone when the product says so, else to those who may download or hold a token.</summary>
/// <param name="web">The shared handling.</param>
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="releases">The releases.</param>
/// <param name="people">The users.</param>
/// <param name="visits">Notes where accounts ask from.</param>
internal sealed class ReleaseEndpoints(IWeb web, IStore store, IAccess access, IReleases releases, IPeople people, IVisits visits) : IEndpoints
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        string root = DevRoutes.Releases + "{suiteId}/{productId}/";
        app.MapGet(root + "latest", (HttpContext context, string suiteId, string productId, int? major, int? minor)
            => web.Answer(context, () => Describe(context, suiteId, productId, suite
                => releases.Latest(suite, productId, null, major, minor)))).AllowAnonymous();
        app.MapGet(root + "{version}", (HttpContext context, string suiteId, string productId, string version)
            => web.Answer(context, () => Describe(context, suiteId, productId, suite => Find(suite, productId, version)))).AllowAnonymous();
        app.MapGet(root + "{version}/files/{name}", (HttpContext context, string suiteId, string productId, string version, string name)
            => web.Answer(context, () => Download(context, suiteId, productId, version, name))).AllowAnonymous();
    }

    private ReleaseData? Find(SuiteState suite, string productId, string version)
        => suite.Releases.FirstOrDefault(release => release.ProductId == productId && release.IsPublished && release.Version == version);

    private string? Token(HttpContext context)
    {
        string header = context.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim()
            : context.Request.Query["token"].ToString() is { Length: > 0 } query ? query
            : null;
    }

    private SuiteState Require(HttpContext context, Caller caller, string suiteId, string productId)
    {
        SuiteState suite = store.Suite(suiteId) ?? throw DevException.Missing("The product");
        ProductData product = suite.Products.Find(productId) ?? throw DevException.Missing("The product");
        // A download token does not let in whom the suite refuses.
        if (access.IsRefused(suite.Data, caller.Id))
        {
            throw DevException.Forbidden("You may not get these releases.");
        }

        if (access.Has(suite.Data, caller.Id, PermissionKeys.Download, product))
        {
            visits.Note(suite, caller);
            return suite;
        }

        string? hash = Token(context) is { } token ? Ids.Hash(token) : null;
        return product.Tokens.Any(item => item.Hash == hash) ? suite : throw DevException.Forbidden("These releases need a download token.");
    }

    private async Task<IResult> Describe(HttpContext context, string suiteId, string productId, Func<SuiteState, ReleaseData?> find)
    {
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        PublishedRelease found = await store.Run(
            () =>
            {
                SuiteState suite = Require(context, caller, suiteId, productId);
                ReleaseData release = find(suite) ?? throw DevException.Missing("The release");

                // A token given in the address is carried to the files, which are fetched by address alone.
                string suffix = context.Request.Query["token"].ToString() is { Length: > 0 } token ? "?token=" + Uri.EscapeDataString(token) : "";
                string url = $"{caller.AppUrl.TrimEnd('/')}/{DevRoutes.Releases}{suiteId}/{productId}/{release.Version}/files/";
                return new PublishedRelease
                {
                    Version = release.Version,
                    Time = release.Time,
                    Notes = release.Notes,
                    Summary = release.Highlights,
                    Files = release.IsRetired ? [] : [.. release.Files.Select(file => new PublishedFile { Name = file.Name, Size = file.Size, Sha256 = file.Sha256, Url = url + Uri.EscapeDataString(file.Name) + suffix })],
                    Links = [.. release.Links.Where(link => suite.Products.Find(link.ProductId) is { } linked && (linked.Id == productId || access.SeesReleases(suite.Data, caller.Id, linked)))],
                };
            },
            context.RequestAborted);
        return Results.Json(found, DevJson.Options);
    }

    private async Task<IResult> Download(HttpContext context, string suiteId, string productId, string version, string name)
    {
        Caller caller = web.Caller(context);
        await people.Refresh(caller.User, context.RequestAborted);
        (string path, string checksum) = await store.Run(
            () =>
            {
                SuiteState suite = Require(context, caller, suiteId, productId);
                return Find(suite, productId, version) is { IsRetired: false } release && release.Files.FirstOrDefault(file => file.Name == name) is { } file
                    ? (Path.Combine(releases.Folder(suite, release.Id), name), file.Sha256)
                    : throw DevException.Missing("The file");
            },
            context.RequestAborted);
        FileInfo found = new(path);
        if (!found.Exists || found.LinkTarget is not null)
        {
            throw DevException.Missing("The file");
        }

        // The tag changes whenever the file does, so that a download only goes on with the file it began with.
        EntityTag tag = new($"\"{checksum}-{found.LastWriteTimeUtc.Ticks:x}-{found.Length:x}\"");
        return Results.File(path, "application/octet-stream", name, found.LastWriteTimeUtc, tag, enableRangeProcessing: true);
    }
}
