namespace Markwardt.Portal.Dev;

/// <summary>What runners ask, signed in by their token or a run's ticket rather than by the portal.</summary>
/// <param name="web">The shared handling.</param>
/// <param name="runners">The runners.</param>
/// <param name="parts">Puts together files sent in parts.</param>
/// <param name="downloads">The runner packages.</param>
/// <param name="asks">Takes the answers to what runners were asked.</param>
/// <param name="portal">Says where Dev is, and whether it is in maintenance.</param>
internal sealed class RunnerEndpoints(IWeb web, IRunnerService runners, IRunnerDownloads downloads, IRunnerAsks asks, [FromKeyedServices(DevModule.Key)] IPartUploads parts, [FromKeyedServices(DevModule.Key)] IPortal portal) : IEndpoints
{
    private readonly long requestLimit = 16L * 1024 * 1024;
    private readonly long uploadLimit = 2L * 1024 * 1024 * 1024;

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost(DevRoutes.Runner + "{name}", (HttpContext context, string name) => web.Answer(context, () => Request(context, name))).AllowAnonymous();
        app.MapGet(DevRoutes.RunnerBlob + "{jobId}", (HttpContext context, string jobId, string sha256)
            => web.Answer(context, async () =>
            {
                string computerId = await Require(context);
                if (portal.InMaintenance)
                {
                    return Later();
                }

                if (await runners.Blob(computerId, jobId, sha256, context.RequestAborted) is not var (content, size))
                {
                    throw DevException.Missing("The file");
                }

                context.Response.ContentLength = size;
                return Results.Stream(content, "application/octet-stream");
            })).AllowAnonymous();
        app.MapPost(DevRoutes.RunnerUpload + "{jobId}", (HttpContext context, string jobId, string name, string? upload, long? offset, long? size)
            => web.Answer(context, async () =>
            {
                string computerId = await Require(context);
                if (portal.InMaintenance)
                {
                    return Later();
                }

                if (upload is null)
                {
                    web.Allow(context, uploadLimit);
                    await runners.Upload(computerId, jobId, name, context.Request.Body, context.RequestAborted);
                    return Results.Json(new Done(), DevJson.Options);
                }

                if (size > uploadLimit)
                {
                    throw new DevException("The file is too large.", StatusCodes.Status413PayloadTooLarge);
                }

                web.Allow(context, PartUpload.LargestPart);
                PartTaken<Done> taken = await parts.Take(
                    new()
                    {
                        Folder = await runners.PartFolder(computerId, jobId, name, context.RequestAborted),
                        Owner = computerId,
                        Id = upload,
                        Size = size ?? 0,
                        Offset = offset ?? -1,
                    },
                    context.Request.Body,
                    context.Request.ContentLength,
                    async (whole, token) =>
                    {
                        await runners.Upload(computerId, jobId, name, whole, token);
                        return new Done();
                    },
                    context.RequestAborted);
                return taken.Answer is { } done
                    ? Results.Json(done, DevJson.Options)
                    : Results.Json(new PartReceived { Received = taken.Received ?? 0 }, DevJson.Options);
            })).AllowAnonymous();
        app.MapGet(DevRoutes.RunnerDownload + "{name}", (string name)
            => downloads.Script(name) is { } script ? Results.File(script, "text/plain; charset=utf-8")
                : downloads.Open(name) is { } package ? Results.File(package, "application/zip", $"dev-runner-{name}.zip")
                : Results.NotFound()).AllowAnonymous();
    }

    private async Task<string> Require(HttpContext context)
    {
        string header = context.Request.Headers.Authorization.ToString();
        string token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : "";
        return await runners.Authenticate(token, context.RequestAborted) ?? throw new DevException("This runner is not logged in.", StatusCodes.Status401Unauthorized);
    }

    private async Task<IResult> Request(HttpContext context, string name)
    {
        // Registering is without a token: the code is what it has to show. So is asking for proof, which gives nothing away.
        if (name == nameof(ProveServer))
        {
            return await Prove(context);
        }

        // Where Dev is, any visitor knows, and a runner registered nowhere has to learn it too.
        if (name == nameof(GetAddress))
        {
            return Results.Json(new CurrentAddress { Url = (await portal.App(context.RequestAborted)).Url }, DevJson.Options);
        }

        string computerId = name == nameof(PairRunner) ? "" : await Require(context);
        web.Allow(context, requestLimit);
        CancellationToken cancellation = context.RequestAborted;

        // Only asking for what to stop goes on in maintenance; the rest is held by the runner and sent again.
        if (portal.InMaintenance && name != nameof(PollJobs))
        {
            return Later();
        }

        object response;
        switch (name)
        {
            case nameof(PairRunner):
                response = await runners.Pair(await Read<PairRunner>(context), cancellation);
                break;
            case nameof(PollJobs):
                RunnerJobs polled = await runners.Poll(computerId, web.Caller(context).AppUrl, await Read<PollJobs>(context), cancellation);
                response = polled with { Jobs = [.. polled.Jobs.Select(job => Direct(context, job))], Url = (await portal.App(cancellation)).Url };
                break;
            case nameof(GetSourceManifest):
                response = await runners.Manifest(computerId, (await Read<GetSourceManifest>(context)).JobId, cancellation);
                break;
            case nameof(ReportJob):
                await runners.Report(computerId, await Read<ReportJob>(context), cancellation);
                response = new Done();
                break;
            case nameof(MakeImage):
                response = await runners.Image(computerId, await Read<MakeImage>(context), cancellation);
                break;
            case nameof(ReportAnswer):
                asks.Answer(computerId, await Read<ReportAnswer>(context));
                response = new Done();
                break;
            case nameof(ClaimRun):
                response = Direct(context, await runners.Claim(computerId, await Read<ClaimRun>(context), cancellation));
                break;
            case nameof(FinishJob):
                await runners.Finish(computerId, await Read<FinishJob>(context), cancellation);
                response = new Done();
                break;
            default:
                throw DevException.Missing("The request");
        }

        return Results.Json<object>(response, DevJson.Options);
    }

    private IResult Later()
        => Results.Json(new Dictionary<string, string> { ["error"] = "The portal is in maintenance." }, DevJson.Options, statusCode: StatusCodes.Status503ServiceUnavailable);

    // A runner on this computer may ask here rather than by the public address: the port this came in on, and the name asked for.
    private RunnerJob Direct(HttpContext context, RunnerJob job)
        => job with { DirectPort = context.Connection.LocalPort, DirectHost = context.Request.Host.Value };

    // Only to what asked from this computer itself: anything passed on through the public address came from elsewhere,
    // so that nothing in between can have the proof made for it.
    private async Task<IResult> Prove(HttpContext context)
        => context.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address)
            && !context.Request.Headers.Keys.Any(key => key.StartsWith("CF-", StringComparison.OrdinalIgnoreCase) || key.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase) || key.Equals("Forwarded", StringComparison.OrdinalIgnoreCase))
            ? Results.Json(await runners.Prove(await Read<ProveServer>(context), context.RequestAborted), DevJson.Options)
            : throw DevException.Missing("The request");

    private async Task<T> Read<T>(HttpContext context)
        => await JsonSerializer.DeserializeAsync<T>(context.Request.Body, DevJson.Options, context.RequestAborted) ?? throw new DevException("The request is empty.");
}
