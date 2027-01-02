namespace Markwardt.Portal.Dev;

/// <summary>
/// Requests for images on their way between the runner whose work asks for them and the one their image engine is on.
/// The images pass through files of the job, which last until the request is dropped or the job is over; the requests
/// themselves are not stored.
/// </summary>
internal interface IImageExchanges
{
    /// <summary>Has the image engine of a job make images.</summary>
    /// <param name="runner">The runner doing the job.</param>
    /// <param name="request">The request, asked again the same until it is done.</param>
    /// <param name="cancellation">Cancels the wait, not the making.</param>
    /// <returns>The images, or that they are not made yet.</returns>
    Task<ImageAnswer> Make(string runner, MakeImages request, CancellationToken cancellation = default);

    /// <summary>Finds a file of a request for images, once the runner may send or fetch it.</summary>
    /// <param name="runner">Who asks: the one doing the job, or the one that was asked to make the images.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="name">The file, as <see cref="ImageFiles" /> names it.</param>
    /// <param name="isSent">Whether it is to be sent rather than fetched.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Where it is.</returns>
    Task<string> File(string runner, string jobId, string requestId, string name, bool isSent, CancellationToken cancellation = default);

    /// <summary>Puts a file that arrived whole in its place.</summary>
    /// <param name="arrived">The file.</param>
    /// <param name="target">Where <see cref="File" /> said it is.</param>
    void Keep(string arrived, string target);

    /// <summary>Lets go of a request.</summary>
    /// <param name="runner">The runner doing the job.</param>
    /// <param name="request">Which.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task.</returns>
    Task Drop(string runner, DropImages request, CancellationToken cancellation = default);

    /// <summary>Lets go of the requests of jobs that are gone; their files go with the jobs' folders.</summary>
    /// <remarks>Only within <see cref="IStore.Run{T}" />.</remarks>
    void Sweep();
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="engines">The image engines.</param>
/// <param name="limits">Counts the images.</param>
/// <param name="asks">Asks the runner an image engine is on.</param>
/// <param name="time">The clock.</param>
/// <param name="portal">Says when the module stops.</param>
/// <param name="logger">The log.</param>
internal sealed class ImageExchanges(IStore store, IEngines engines, IEngineLimits limits, IRunnerAsks asks, TimeProvider time, [FromKeyedServices(DevModule.Key)] IPortal portal, ILogger<ImageExchanges> logger) : IImageExchanges
{
    private readonly TimeSpan wait = TimeSpan.FromSeconds(45);

    private readonly TimeSpan limit = TimeSpan.FromMinutes(15);

    // So that a job cannot fill the disk with images it never asks for.
    private readonly int mostAtOnce = 8;

    private readonly int longestPrompt = 32_000;

    private readonly ConcurrentDictionary<(string JobId, string RequestId), Exchange> exchanges = new();

    /// <inheritdoc />
    public async Task<ImageAnswer> Make(string runner, MakeImages request, CancellationToken cancellation = default)
    {
        (Exchange? exchange, RunnerQuery? query, string? problem) = await store.Run(() => Begin(runner, request), cancellation);
        if (exchange is null)
        {
            return new() { IsDone = true, Problem = problem };
        }

        if (query is not null)
        {
            _ = Carry(exchange, query);
        }

        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancellation, portal.Stopping);
        await Task.WhenAny(exchange.Answer.Task, Task.Delay(wait, time, ending.Token));
        cancellation.ThrowIfCancellationRequested();
        return exchange.Answer.Task.IsCompleted ? await exchange.Answer.Task : new();
    }

    /// <inheritdoc />
    public Task<string> File(string runner, string jobId, string requestId, string name, bool isSent, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                bool isGiven = ImageFiles.IsGiven(name);
                if (!IsId(requestId) || (!isGiven && !ImageFiles.IsMade(name)))
                {
                    throw DevException.Missing("The file");
                }

                exchanges.TryGetValue((jobId, requestId), out Exchange? exchange);

                // What is given comes from the one doing the job, and what is made goes to it; the rest is for the one that makes it.
                if (isSent != isGiven)
                {
                    return exchange is { IsDone: false } && exchange.RunnerId == runner ? Path.Combine(exchange.Folder, name) : throw DevException.Missing("The file");
                }

                (SuiteState suite, JobData job, ImageUse use) = Work(runner, jobId) ?? throw DevException.Missing("The job");
                string folder = Folder(suite, job, requestId);
                if (isSent)
                {
                    Require(use.Edits, "This work may not change images.");
                    Require(exchange is null, "The images were asked for already.");
                    Require(HasRoom(folder), "Too many images are being made at once.");
                }

                return !isSent && exchange is not { IsDone: true } ? throw DevException.Missing("The file") : Path.Combine(folder, name);
            },
            cancellation);

    /// <inheritdoc />
    public void Keep(string arrived, string target)
    {
        byte[] start = new byte[12];
        using (FileStream content = System.IO.File.OpenRead(arrived))
        {
            content.ReadAtLeast(start, start.Length, false);
        }

        bool isImage = start is [0x89, (byte)'P', (byte)'N', (byte)'G', ..] or [0xFF, 0xD8, 0xFF, ..] or [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P']
            || (start is [(byte)'G', (byte)'I', (byte)'F', (byte)'8', ..] && ImageFiles.IsMade(Path.GetFileName(target)));
        Require(isImage, "That is not an image.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        System.IO.File.Move(arrived, target, true);
    }

    /// <inheritdoc />
    public async Task Drop(string runner, DropImages request, CancellationToken cancellation = default)
    {
        string? folder = await store.Run(() => IsId(request.RequestId) && Work(runner, request.JobId) is { } work ? Folder(work.Suite, work.Job, request.RequestId) : null, cancellation);
        if (folder is not null)
        {
            exchanges.TryRemove((request.JobId, request.RequestId), out _);
            Paths.Delete(folder);
        }
    }

    /// <inheritdoc />
    public void Sweep()
    {
        foreach ((string JobId, string RequestId) key in exchanges.Keys.Where(key => store.Suites.All(suite => suite.Jobs.Find(key.JobId) is null)).ToList())
        {
            exchanges.TryRemove(key, out _);
        }
    }

    // Finds the request where it is under way or done, so that asking again makes nothing twice, or else begins it.
    private (Exchange? Exchange, RunnerQuery? Query, string? Problem) Begin(string runner, MakeImages request)
    {
        if (Work(runner, request.JobId) is not { } work)
        {
            return (null, null, "This work makes no images.");
        }

        (SuiteState suite, JobData job, ImageUse use) = work;
        ImageRequest image = request.Image;
        (string, string) key = (job.Id, image.Id);
        if (exchanges.TryGetValue(key, out Exchange? known))
        {
            return (known, null, null);
        }

        if (!IsId(image.Id))
        {
            return (null, null, "That request cannot be read.");
        }

        string folder = Folder(suite, job, image.Id);
        ImageEngineData? engine = engines.FindImages(use.ImageEngineId);
        string? problem = engine is null || !engines.IsReady(engine) ? "No image can be made just now: the image engine is not there."
            : limits.IsOver(engine, engine.OwnerId == job.UserId && job.IsOwn) ? "No image can be made just now: the image engine is at its limit."
            : Refusal(image, use, engine, folder);
        if (problem is not null)
        {
            return (null, null, problem);
        }

        Exchange begun = exchanges[key] = new() { EngineId = engine!.Id, RunnerId = engine.ComputerId, Folder = folder };
        return (begun, new()
        {
            Id = Ids.New(),
            Kind = RunnerQueryKind.Image,
            Place = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "The runner",
            Provider = ProviderKind.Claude,
            EngineId = engine.Id,
            ImageJobId = job.Id,
            ImageService = engine.Service,
            Image = new()
            {
                Id = image.Id,
                Prompt = image.Prompt,
                Width = Side(image.Width),
                Height = Side(image.Height),
                Count = Math.Clamp(image.Count, 1, ImageFiles.MostMade),
                Quality = use.Quality ?? Known(image.Quality, "Draft", "Standard", "High"),
                Capability = Known(image.Capability, "Fast", "Strong"),
                Transparent = image.Transparent,
                NegativePrompt = image.NegativePrompt,
                Seed = image.Seed,
                Given = image.Given,
                HasMask = image.HasMask,
                Strength = image.Strength is { } strength ? Math.Clamp(strength, 0, 1) : null,
            },
        }, null);
    }

    private string? Refusal(ImageRequest image, ImageUse use, ImageEngineData engine, string folder)
        => string.IsNullOrWhiteSpace(image.Prompt) || image.Prompt.Length > longestPrompt || image.NegativePrompt?.Length > longestPrompt ? $"An image needs a description of up to {longestPrompt} characters."
            : image.Given is < 0 || image.Given > ImageFiles.MostGiven ? $"At most {ImageFiles.MostGiven} images can be given."
            : image.HasMask && image.Given == 0 ? "A mask goes with an image to edit."
            : image.Given > 0 && !use.Edits ? "This work may not change images."
            : engine.IsLocal && image.Given > 1 ? "A local image server edits one image at a time."
            : !HasRoom(folder) ? "Too many images are being made at once."
            : image.Files.All(name => System.IO.File.Exists(Path.Combine(folder, name))) ? null : "An image to edit did not arrive.";

    // Goes on without whoever asked, so that what is made counts also when nobody takes it any more.
    private async Task Carry(Exchange exchange, RunnerQuery query)
    {
        ImageAnswer said;
        try
        {
            ReportAnswer answer = await asks.Ask(exchange.RunnerId, query, limit);
            IReadOnlyList<MadeImage> made = [.. answer.Images.Take(ImageFiles.MostMade)];
            if (made.Count > 0 || answer.GoneModels.Count > 0)
            {
                await store.Run(() =>
                {
                    if (engines.FindImages(exchange.EngineId) is { } engine)
                    {
                        limits.Record(engine, made.Count);
                        engines.GiveUp(engine, answer.GoneModels);
                    }
                });
            }

            string? problem = answer.Problem
                ?? (made.Count == 0 ? "No image was made."
                    : Enumerable.Range(0, made.Count).All(index => System.IO.File.Exists(Path.Combine(exchange.Folder, ImageFiles.Made(index)))) ? null
                    : "The image was made, but did not arrive.");
            said = new() { IsDone = true, Images = problem is null ? made : [], Problem = problem };
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Images could not be made.");
            said = new() { IsDone = true, Problem = "No image can be made just now." };
        }

        foreach (string name in query.Image!.Files)
        {
            string file = Path.Combine(exchange.Folder, name);
            if (System.IO.File.Exists(file))
            {
                System.IO.File.Delete(file);
            }
        }

        exchange.Answer.TrySetResult(said);
    }

    // Only work that writes files makes images.
    private (SuiteState Suite, JobData Job, ImageUse Use)? Work(string runner, string jobId)
        => store.Global.Runners.Find(runner)?.Taken.FirstOrDefault(taken => taken.JobId == jobId) is { } taken
            && store.Suite(taken.SuiteId) is { } suite
            && suite.Jobs.Find(jobId) is { Delivered: not null, Kind: JobKind.Work or JobKind.Update or JobKind.Merge or JobKind.Fix, Image: { } use } job && job.ComputerId == runner
                ? (suite, job, use)
                : null;

    private string Folder(SuiteState suite, JobData job, string requestId)
        => Path.Combine(suite.Location, "runner", job.Id, "images", requestId);

    private bool HasRoom(string folder)
        => Directory.Exists(folder) || !Directory.Exists(Path.GetDirectoryName(folder)) || Directory.GetDirectories(Path.GetDirectoryName(folder)!).Length < mostAtOnce;

    private bool IsId(string id)
        => id.Length == 32 && id.All(char.IsAsciiHexDigitLower);

    private int? Side(int? pixels)
        => pixels is { } given ? Math.Clamp(given, 64, 4096) : null;

    private string? Known(string? value, params string[] known)
        => known.FirstOrDefault(item => item == value);

    private void Require(bool isMet, string problem)
    {
        if (!isMet)
        {
            throw new DevException(problem);
        }
    }

    /// <summary>One request under way or done.</summary>
    private sealed record Exchange
    {
        /// <summary>Gets the image engine.</summary>
        public required string EngineId { get; init; }

        /// <summary>Gets the runner it is on.</summary>
        public required string RunnerId { get; init; }

        /// <summary>Gets the folder of the files.</summary>
        public required string Folder { get; init; }

        /// <summary>Gets what came of it.</summary>
        public TaskCompletionSource<ImageAnswer> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets a value indicating whether it is over.</summary>
        public bool IsDone => Answer.Task.IsCompleted;
    }
}
