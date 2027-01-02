namespace Markwardt.Portal.Dev;

/// <summary>What runners ask, signed in by their token or a run's ticket rather than by the portal.</summary>
/// <param name="web">The shared handling.</param>
/// <param name="runners">The runners.</param>
/// <param name="parts">Puts together files sent in parts.</param>
/// <param name="images">The images under way.</param>
/// <param name="downloads">The runner packages.</param>
/// <param name="worker">Runs git.</param>
/// <param name="portal">Says where Dev is, and whether it is in maintenance.</param>
/// <param name="maintenance">Says whether an update is settling.</param>
internal sealed class RunnerEndpoints(IWeb web, IRunnerService runners, IImageExchanges images, IRunnerDownloads downloads, IWorkerClient worker, [FromKeyedServices(DevModule.Key)] IPartUploads parts, [FromKeyedServices(DevModule.Key)] IPortal portal, IMaintenance maintenance) : IEndpoints
{
    private readonly long requestLimit = 16L * 1024 * 1024;
    private readonly long fetchLimit = 1024 * 1024;
    private readonly long uploadLimit = 2L * 1024 * 1024 * 1024;

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost(DevRoutes.Runner + "{name}", (HttpContext context, string name) => web.Answer(context, () => Request(context, name), true)).AllowAnonymous();
        app.MapGet(DevRoutes.RunnerBlob + "{jobId}", (HttpContext context, string jobId, string id) => Answer(context, async runner =>
            await runners.Attachment(runner, jobId, id, context.RequestAborted) is { } path && File.Exists(path)
                ? Results.File(path, "application/octet-stream", enableRangeProcessing: true)
                : throw DevException.Missing("The file"))).AllowAnonymous();
        app.MapPost(DevRoutes.RunnerFetch + "{jobId}/{productId}", (HttpContext context, string jobId, string productId) => Answer(context, async runner =>
        {
            web.Allow(context, fetchLimit);
            GitView view = await runners.Fetching(runner, jobId, productId, context.RequestAborted);
            return Results.Stream(await worker.Serve(view, context.Request.Body, context.RequestAborted), "application/octet-stream");
        })).AllowAnonymous();
        app.MapGet(DevRoutes.RunnerLfs + "{jobId}/{productId}/{id}", (HttpContext context, string jobId, string productId, string id) => Answer(context, async runner =>
        {
            long start = context.Request.GetTypedHeaders().Range is { Unit.Value: "bytes", Ranges: { Count: 1 } ranges } ? ranges.First().From ?? 0 : 0;
            (Stream content, long size) = await runners.Large(runner, jobId, productId, id, start, context.RequestAborted);
            context.Response.ContentLength = size - start;
            if (start > 0)
            {
                context.Response.StatusCode = StatusCodes.Status206PartialContent;
                context.Response.Headers.ContentRange = $"bytes {start}-{size - 1}/{size}";
            }

            return Results.Stream(content, "application/octet-stream");
        })).AllowAnonymous();
        app.MapPost(DevRoutes.RunnerLfs + "{jobId}/{productId}/{id}", (HttpContext context, string jobId, string id, long offset, long size) => Answer(context, async runner =>
        {
            web.Allow(context, PartUpload.LargestPart);
            string folder = await runners.Incoming(runner, jobId, context.RequestAborted);
            return runners.IsWanted(jobId, id, size)
                ? await Part(context, folder, runner, id[..32], offset, size, async (path, token) =>
                {
                    await runners.Keep(runner, jobId, new() { Id = id, Size = size }, path, token);
                    return new Done();
                })
                : throw DevException.Missing("The file");
        })).AllowAnonymous();
        app.MapPost(DevRoutes.RunnerPush + "{jobId}", (HttpContext context, string jobId, string commit, string upload, long offset, long size) => Answer(context, async runner =>
        {
            web.Allow(context, PartUpload.LargestPart);
            string folder = await runners.Incoming(runner, jobId, context.RequestAborted);
            return size <= uploadLimit
                ? await Part(context, folder, runner, upload, offset, size, (path, token) => runners.Push(runner, jobId, commit, path, token), received => runners.Pushed(runner, jobId, commit, received, context.RequestAborted))
                : throw new DevException("What was altered is too large.", StatusCodes.Status413PayloadTooLarge);
        })).AllowAnonymous();
        app.MapPost(DevRoutes.RunnerUpload + "{jobId}", (HttpContext context, string jobId, string name, string? upload, long? offset, long? size) => Answer(context, async runner =>
        {
            if (upload is null)
            {
                web.Allow(context, uploadLimit);
                await runners.Upload(runner, jobId, name, context.Request.Body, context.RequestAborted);
                return Results.Json(new Done(), DevJson.Options);
            }

            if (size > uploadLimit)
            {
                throw new DevException("The file is too large.", StatusCodes.Status413PayloadTooLarge);
            }

            web.Allow(context, PartUpload.LargestPart);

            // Checks the runner, the job and the name too, with every part.
            string folder = await runners.PartFolder(runner, jobId, name, context.RequestAborted);
            return await Part(context, folder, runner, upload, offset ?? -1, size ?? 0, (path, _) =>
            {
                // Where a file sent at once is written: among the job's work, beside its parts.
                string target = Path.Combine(Path.GetDirectoryName(folder)!, "work", name);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(path, target, true);
                return Task.FromResult(new Done());
            });
        })).AllowAnonymous();
        app.MapGet(DevRoutes.RunnerImage + "{jobId}/{requestId}/{name}", (HttpContext context, string jobId, string requestId, string name) => Answer(context, async runner =>
            await images.File(runner, jobId, requestId, name, false, context.RequestAborted) is { } path && File.Exists(path)
                ? Results.File(path, "application/octet-stream", enableRangeProcessing: true)
                : throw DevException.Missing("The file"))).AllowAnonymous();
        app.MapPost(DevRoutes.RunnerImage + "{jobId}/{requestId}/{name}", (HttpContext context, string jobId, string requestId, string name, string upload, long offset, long size) => Answer(context, async runner =>
        {
            web.Allow(context, PartUpload.LargestPart);
            string target = await images.File(runner, jobId, requestId, name, true, context.RequestAborted);
            long largest = ImageFiles.IsGiven(name) ? ImageFiles.LargestGiven : ImageFiles.LargestMade;
            return size <= largest
                ? await Part(context, Path.Combine(Path.GetDirectoryName(target)!, "parts"), runner, upload, offset, size, (path, _) =>
                {
                    images.Keep(path, target);
                    return Task.FromResult(new Done());
                })
                : throw new DevException($"An image of more than {largest / 1024 / 1024} MB is not taken.", StatusCodes.Status413PayloadTooLarge);
        })).AllowAnonymous();
        app.MapGet(DevRoutes.RunnerDownload + "{name}", (string name)
            => downloads.Script(name) is { } script ? Results.File(script, "text/plain; charset=utf-8")
                : downloads.Open(name) is { } package ? Results.File(package, "application/zip", $"dev-runner-{name}.zip")
                : Results.NotFound()).AllowAnonymous();
    }

    // What only a logged in runner gets, and nobody in maintenance, when it asks again later.
    private Task<IResult> Answer(HttpContext context, Func<string, Task<IResult>> handle)
        => web.Answer(context, async () =>
        {
            string runner = await Require(context);
            return portal.InMaintenance || maintenance.IsSettling ? Later() : await handle(runner);
        }, true);

    private async Task<IResult> Part<T>(HttpContext context, string folder, string owner, string id, long offset, long size, Func<string, CancellationToken, Task<T>> complete, Func<T, Task>? answered = null)
        where T : class
    {
        PartTaken<T> taken = await parts.Take(new() { Folder = folder, Owner = owner, Id = id, Size = size, Offset = offset }, context.Request.Body, context.Request.ContentLength, complete, context.RequestAborted);
        if (taken.Answer is { } answer && answered is not null)
        {
            await answered(answer);
        }

        return taken.Answer is { } done
            ? Results.Json(done, DevJson.Options)
            : Results.Json(new PartReceived { Received = taken.Received ?? 0 }, DevJson.Options);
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
        if ((portal.InMaintenance || maintenance.IsSettling) && name != nameof(PollJobs))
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
            case nameof(MakeImages):
                response = await images.Make(computerId, await Read<MakeImages>(context), cancellation);
                break;
            case nameof(DropImages):
                await images.Drop(computerId, await Read<DropImages>(context), cancellation);
                response = new Done();
                break;
            case nameof(UseJournal):
                response = await runners.Journal(computerId, await Read<UseJournal>(context), cancellation);
                break;
            case nameof(ReportAnswer):
                await runners.Answered(computerId, await Read<ReportAnswer>(context), cancellation);
                response = new Done();
                break;
            case nameof(ClaimRun):
                response = Direct(context, await runners.Claim(computerId, await Read<ClaimRun>(context), cancellation));
                break;
            case nameof(OfferFiles):
                response = await runners.Offer(computerId, await Read<OfferFiles>(context), cancellation);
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
