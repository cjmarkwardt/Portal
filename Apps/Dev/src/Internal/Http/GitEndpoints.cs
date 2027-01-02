namespace Markwardt.Portal.Dev;

/// <summary>
/// Git's own HTTP interface, read-only, at each product's address with <c>.git</c> added: clone, fetch and Git LFS
/// downloads, answered by the worker and passed through as they come. Git logs in with a personal access token; who the
/// portal's login says is asking counts for nothing here.
/// </summary>
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="repositories">What may be cloned.</param>
/// <param name="tokens">The access tokens.</param>
/// <param name="limits">What holds git back.</param>
/// <param name="people">The users.</param>
/// <param name="worker">Runs git.</param>
/// <param name="maintenance">Says when nothing is done.</param>
/// <param name="portal">Hashes addresses.</param>
/// <param name="logger">Reports what went wrong.</param>
internal sealed class GitEndpoints(IStore store, IAccess access, IGitRepositories repositories, IGitTokens tokens, IGitLimits limits, IPeople people, IWorkerClient worker, IMaintenance maintenance, [FromKeyedServices(DevModule.Key)] IPortal portal, ILogger<GitEndpoints> logger) : IEndpoints
{
    private readonly string lfsType = "application/vnd.git-lfs+json";
    private readonly long fetchLimit = 16L * 1024 * 1024;
    private readonly long batchLimit = 1024 * 1024;
    private readonly int mostObjects = 1000;
    private readonly Regex objectId = new(@"^[0-9a-f]{64}\z");

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        foreach (string root in (string[])["{suite}.git", "{suite}/{product}.git"])
        {
            app.MapGet($"{root}/info/refs", (RequestDelegate)(context => Answer(context, false, Refs))).AllowAnonymous();
            app.MapPost($"{root}/git-upload-pack", (RequestDelegate)(context => Answer(context, false, Fetch))).AllowAnonymous();
            app.MapPost($"{root}/git-receive-pack", (RequestDelegate)(context => Answer(context, false, (_, _) => throw NoPush()))).AllowAnonymous();
            app.MapPost($"{root}/info/lfs/objects/batch", (RequestDelegate)(context => Answer(context, true, Batch))).AllowAnonymous();
            app.MapGet($"{root}/info/lfs/objects/{{oid}}", (RequestDelegate)(context => Answer(context, true, Content))).AllowAnonymous();

            // Nothing else is there, such as locks, and what git asks is never answered by a page of the web app.
            app.Map($"{root}/{{*rest:required}}", (RequestDelegate)(context => Answer(context, context.Request.Path.Value!.Contains("/info/lfs/", StringComparison.Ordinal), (_, _) => throw DevException.Missing("The address")))).AllowAnonymous();
        }
    }

    private DevException NoPush()
        => DevException.Forbidden("Push is not supported: this repository is read-only.");

    private async Task Answer(HttpContext context, bool isLfs, Func<HttpContext, IGitPace, Task> handle)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";

        // What is served is what people wrote, which a browser must never take for a page of Dev.
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        using IGitPace pace = limits.Pace(context.RequestAborted);
        try
        {
            if (maintenance.IsOn)
            {
                throw new DevException("The portal is in maintenance. Try again shortly.", StatusCodes.Status503ServiceUnavailable);
            }

            await handle(context, pace);
        }
        catch (DevException exception) when (!context.Response.HasStarted)
        {
            await Refuse(context, isLfs, exception.Status, exception.Message);
        }
        catch (BadHttpRequestException exception) when (!context.Response.HasStarted)
        {
            await Refuse(context, isLfs, exception.StatusCode, "The request is not accepted.");
        }
        catch (JsonException) when (!context.Response.HasStarted)
        {
            await Refuse(context, isLfs, StatusCodes.Status400BadRequest, "The request is not understood.");
        }
        catch (OperationCanceledException) when (pace.IsOver && !context.Response.HasStarted)
        {
            await Refuse(context, isLfs, StatusCodes.Status503ServiceUnavailable, "It took too long to prepare. Try again later.");
        }
        catch (Exception exception)
        {
            if (!context.RequestAborted.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Serving {Path} failed.", context.Request.Path);
                if (!context.Response.HasStarted)
                {
                    await Refuse(context, isLfs, StatusCodes.Status500InternalServerError, "Something went wrong on the server.");
                    return;
                }
            }

            // What was begun is cut off, so that it is not taken for whole.
            context.Abort();
        }
    }

    private async Task Refuse(HttpContext context, bool isLfs, int status, string message)
    {
        context.Response.StatusCode = status;
        context.Response.ContentLength = null;
        if (isLfs)
        {
            context.Response.ContentType = lfsType;
            await context.Response.WriteAsync(JsonSerializer.Serialize(new JsonObject { ["message"] = message }), context.RequestAborted);
            return;
        }

        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync(message + "\n", context.RequestAborted);
    }

    // Asks git to log in, which is all that is said to whoever gave no token, whether or not there is anything here.
    private Task Challenge(HttpContext context, bool isLfs)
    {
        context.Response.Headers.WWWAuthenticate = "Basic realm=\"Dev\", charset=\"UTF-8\"";
        context.Response.Headers["LFS-Authenticate"] = "Basic realm=\"Dev\"";
        return Refuse(context, isLfs, StatusCodes.Status401Unauthorized, "Log in with a personal access token as the password.");
    }

    private string Address(HttpContext context)
        => context.Connection.RemoteIpAddress is { } remote ? portal.Addresses.Hash(remote) : "";

    // The password of HTTP Basic; the user name says nothing, the token being one account's.
    private string Password(string header)
    {
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase) || header.Length > 1024)
        {
            return "";
        }

        try
        {
            string pair = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..].Trim()));
            return pair.IndexOf(':') is >= 0 and int colon ? pair[(colon + 1)..] : "";
        }
        catch (FormatException)
        {
            return "";
        }
    }

    // What the request names, for whoever asks; null once it has been refused.
    private async Task<(GitView View, PortalUser? User)?> Open(HttpContext context, bool isLfs, CancellationToken cancellation = default)
    {
        PortalIdentity identity = context.PortalIdentity ?? throw new DevException("The request did not come through the portal.");
        string address = Address(context);
        string header = context.Request.Headers.Authorization.ToString();
        PortalUser? user = null;
        if (header.Length > 0)
        {
            if (limits.IsBlocked(address))
            {
                context.Response.Headers.RetryAfter = "900";
                throw new DevException("Too many bad tokens came from this address. Try again later.", StatusCodes.Status429TooManyRequests);
            }

            string token = Password(header);
            if (await store.Run(() => tokens.Owner(token), cancellation) is { } owner)
            {
                await people.Refresh(cancellation: cancellation);

                // Only those who may log in: not one disabled or not yet confirmed.
                user = people.Find(owner);
            }

            if (user is null)
            {
                limits.Fail(address);
                await Challenge(context, isLfs);
                return null;
            }
        }

        IPAddress? remote = context.Connection.RemoteIpAddress;
        Caller caller = new()
        {
            User = user,
            AppUrl = identity.AppUrl,
            PortalUrl = identity.PortalUrl,
            Address = remote is null || IPAddress.IsLoopback(remote) ? null : address,
        };

        // For the rest of this method, which is where access is decided.
        access.Apply(caller);
        string suite = (string)context.Request.RouteValues["suite"]!;
        string? product = context.Request.RouteValues["product"] as string;
        if (await store.Run(() => repositories.Find(suite, product, caller), cancellation) is { } view)
        {
            return (view, user);
        }

        if (user is null)
        {
            await Challenge(context, isLfs);
            return null;
        }

        throw DevException.Missing("The repository");
    }

    private async Task<IDisposable?> Turn(HttpContext context, PortalUser? user, bool isContent, CancellationToken cancellation = default)
    {
        if (user is not null)
        {
            return null;
        }

        if (await limits.Enter(Address(context), isContent, cancellation) is { } turn)
        {
            return turn;
        }

        context.Response.Headers.RetryAfter = "30";
        throw new DevException("Too many clones run at once. Try again shortly, or log in with a token.", StatusCodes.Status429TooManyRequests);
    }

    private async Task Refs(HttpContext context, IGitPace pace)
    {
        CancellationToken cancellation = pace.Token;
        string service = context.Request.Query["service"].ToString();
        if (service == "git-receive-pack")
        {
            throw NoPush();
        }

        if (service != "git-upload-pack")
        {
            throw DevException.Forbidden("Only clone and fetch with git are served.");
        }

        if (await Open(context, false, cancellation) is not var (view, user))
        {
            return;
        }

        using IDisposable? turn = await Turn(context, user, false, cancellation);
        await using Stream refs = await worker.Serve(view, null, cancellation);
        context.Response.ContentType = "application/x-git-upload-pack-advertisement";
        await context.Response.Body.WriteAsync("001e# service=git-upload-pack\n0000"u8.ToArray(), cancellation);
        await pace.Send(refs, context.Response.Body);
    }

    private async Task Fetch(HttpContext context, IGitPace pace)
    {
        CancellationToken cancellation = pace.Token;
        if (context.Request.ContentType != "application/x-git-upload-pack-request")
        {
            throw new DevException("That is not a request of git.", StatusCodes.Status415UnsupportedMediaType);
        }

        string encoding = context.Request.Headers.ContentEncoding.ToString();
        if (encoding is not ("" or "gzip"))
        {
            throw new DevException("That encoding is not understood.", StatusCodes.Status415UnsupportedMediaType);
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = fetchLimit;
        }

        if (await Open(context, false, cancellation) is not var (view, user))
        {
            return;
        }

        using IDisposable? turn = await Turn(context, user, false, cancellation);
        await using Stream pack = await worker.Serve(view with { IsCompressed = encoding == "gzip" }, context.Request.Body, cancellation);
        context.Response.ContentType = "application/x-git-upload-pack-result";
        await pace.Send(pack, context.Response.Body);
    }

    private async Task Batch(HttpContext context, IGitPace pace)
    {
        CancellationToken cancellation = pace.Token;
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = batchLimit;
        }

        using MemoryStream body = new();
        byte[] buffer = new byte[16 * 1024];
        while (await context.Request.Body.ReadAsync(buffer, cancellation) is > 0 and int count)
        {
            if (body.Length + count > batchLimit)
            {
                throw new DevException("The request is too large.", StatusCodes.Status413PayloadTooLarge);
            }

            body.Write(buffer, 0, count);
        }

        using JsonDocument request = JsonDocument.Parse(body.ToArray());
        if (request.RootElement.ValueKind != JsonValueKind.Object
            || !request.RootElement.TryGetProperty("operation", out JsonElement operation) || operation.ValueKind != JsonValueKind.String
            || !request.RootElement.TryGetProperty("objects", out JsonElement objects) || objects.ValueKind != JsonValueKind.Array || objects.GetArrayLength() > mostObjects)
        {
            throw new DevException("The request is not understood.");
        }

        if (operation.GetString() != "download")
        {
            throw NoPush();
        }

        List<string> ids = [.. objects.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("oid", out JsonElement oid) && oid.ValueKind == JsonValueKind.String && objectId.IsMatch(oid.GetString()!)
            ? oid.GetString()!
            : throw new DevException("That is not the identifier of a file.", StatusCodes.Status422UnprocessableEntity))];
        if (await Open(context, true, cancellation) is not var (view, user))
        {
            return;
        }

        IReadOnlyDictionary<string, long> sizes = (await worker.Send(new FindLfs { Suite = view.Suite, ProductId = view.ProductId, Ids = ids }, cancellation)).Sizes;
        string root = context.PortalIdentity!.AppUrl.TrimEnd('/') + context.Request.Path.ToUriComponent()[..^"batch".Length];
        JsonArray answers = [];
        foreach (string id in ids)
        {
            JsonObject answer = new() { ["oid"] = id };
            if (sizes.TryGetValue(id, out long length))
            {
                JsonObject download = new() { ["href"] = root + id };
                if (user is not null)
                {
                    // The caller's own, so that git-lfs does not ask for it again with each file.
                    download["header"] = new JsonObject { ["Authorization"] = context.Request.Headers.Authorization.ToString() };
                }

                answer["size"] = length;
                answer["authenticated"] = true;
                answer["actions"] = new JsonObject { ["download"] = download };
            }
            else
            {
                answer["size"] = 0;
                answer["error"] = new JsonObject { ["code"] = StatusCodes.Status404NotFound, ["message"] = "The file is not there." };
            }

            answers.Add(answer);
        }

        context.Response.ContentType = lfsType;
        await context.Response.WriteAsync(new JsonObject { ["transfer"] = "basic", ["objects"] = answers }.ToJsonString(), cancellation);
    }

    private async Task Content(HttpContext context, IGitPace pace)
    {
        CancellationToken cancellation = pace.Token;
        string id = (string)context.Request.RouteValues["oid"]!;
        if (await Open(context, true, cancellation) is not var (view, user))
        {
            return;
        }

        if (!objectId.IsMatch(id) || !(await worker.Send(new FindLfs { Suite = view.Suite, ProductId = view.ProductId, Ids = [id] }, cancellation)).Sizes.TryGetValue(id, out long length))
        {
            throw DevException.Missing("The file");
        }

        // A file is named by its content, so what is at its address never changes.
        string tag = $"\"{id}\"";
        (long start, long count) = (0, length);
        ByteRange? range = Range(context, tag);
        if (range is { From: { } from })
        {
            if (from >= length)
            {
                context.Response.Headers.ContentRange = $"bytes */{length}";
                throw new DevException("The file ends before that.", StatusCodes.Status416RangeNotSatisfiable);
            }

            (start, count) = (from, Math.Min(range.To ?? long.MaxValue, length - 1) - from + 1);
        }

        using IDisposable? turn = await Turn(context, user, true, cancellation);
        await using Stream content = await worker.Read(new ReadSource { Suite = view.Suite, ProductId = view.ProductId, Object = id, IsLfs = true, Offset = start }, cancellation);
        if (range is not null)
        {
            context.Response.StatusCode = StatusCodes.Status206PartialContent;
            context.Response.Headers.ContentRange = $"bytes {start}-{start + count - 1}/{length}";
        }

        context.Response.Headers.AcceptRanges = "bytes";
        context.Response.Headers.ETag = tag;
        context.Response.ContentType = "application/octet-stream";
        context.Response.Headers.ContentDisposition = "attachment";
        context.Response.ContentLength = count;
        await pace.Send(content, context.Response.Body, count);
    }

    // The one range with a start that was asked for; anything else is answered with the whole file, as HTTP lets it be.
    private ByteRange? Range(HttpContext context, string tag)
    {
        string condition = context.Request.Headers.IfRange.ToString();
        return (condition.Length == 0 || condition == tag)
            && context.Request.GetTypedHeaders().Range is { Ranges: { Count: 1 } ranges } asked && asked.Unit == "bytes" && ranges.First().From is not null
                ? ranges.First()
                : null;
    }
}
