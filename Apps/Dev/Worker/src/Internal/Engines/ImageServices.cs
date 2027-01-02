namespace Markwardt.Portal.Dev.Worker;

/// <summary>Image services through Live AI: OpenAI, and local servers with the AUTOMATIC1111 API.</summary>
internal interface IImageServices
{
    /// <summary>Makes images with a service, or edits others into them.</summary>
    /// <param name="request">What to make, and with what.</param>
    /// <param name="cancellation">Gives it up.</param>
    /// <returns>The images, or why there are none.</returns>
    Task<GeneratedImages> Make(GenerateImage request, CancellationToken cancellation = default);

    /// <summary>Gets the models a service offers.</summary>
    /// <param name="request">The service.</param>
    /// <param name="cancellation">Gives it up.</param>
    /// <returns>The models, or why there are none.</returns>
    Task<ModelList> Models(ListImageServiceModels request, CancellationToken cancellation = default);

    /// <summary>Gets what a conversation makes its images with, which asks whoever runs the worker for them.</summary>
    /// <param name="offer">What its AI may do with images.</param>
    /// <param name="sink">Is asked for the images.</param>
    /// <returns>The setup.</returns>
    PromptImageSetup Forward(ImageOffer offer, IEngineSink sink);
}

/// <inheritdoc />
internal sealed class ImageServices : IImageServices
{
    private readonly IPrompters prompters;

    private readonly WorkerOptions options;

    private readonly string root;

    private readonly IPromptImageGenerator.IFactory generators = new IPromptImageGenerator.Factory();

    /// <summary>Makes it, without what requests left that a stop cut off.</summary>
    /// <param name="prompters">Lists the models.</param>
    /// <param name="options">How the worker was started.</param>
    public ImageServices(IPrompters prompters, WorkerOptions options)
    {
        this.prompters = prompters;
        this.options = options;
        root = Path.Combine(options.Data, "images");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    /// <inheritdoc />
    public async Task<GeneratedImages> Make(GenerateImage request, CancellationToken cancellation = default)
    {
        ImageService service = request.Service;
        IReadOnlyList<string> gone = [];
        try
        {
            IReadOnlyList<PromptImageResult> made;
            try
            {
                made = await Generate(request, service, cancellation);
            }
            catch (PromptException exception) when (!service.IsLocal && (exception.Failure.Code == "missing_model" || exception.Failure.Kind is PromptFailureKind.InvalidRequest or PromptFailureKind.Authentication or PromptFailureKind.Unknown))
            {
                // OpenAI retires image models, which shows only once one is asked for.
                gone = await Gone(service, request.ApiKey, cancellation);
                if (gone.Count == 0)
                {
                    throw;
                }

                made = await Generate(request, service with { FastModel = Kept(service.FastModel, gone), StrongModel = Kept(service.StrongModel, gone) }, cancellation);
            }

            MadeImage[] images = [.. made.Take(ImageFiles.MostMade).Select(image => new MadeImage { Seed = image.Seed })];
            for (int index = 0; index < images.Length; index++)
            {
                await File.WriteAllBytesAsync(Path.Combine(request.Folder, ImageFiles.Made(index)), made[index].Content, cancellation);
            }

            return new() { Images = images, GoneModels = gone, Problem = images.Length > 0 ? null : "No image was made." };
        }
        catch (PromptException exception)
        {
            return new() { GoneModels = gone, Problem = Said(exception, service) };
        }
    }

    /// <inheritdoc />
    public async Task<ModelList> Models(ListImageServiceModels request, CancellationToken cancellation = default)
    {
        ImageService service = request.Service;
        if (!service.IsLocal && string.IsNullOrEmpty(request.ApiKey))
        {
            return new() { Problem = "It has no API key." };
        }

        try
        {
            IReadOnlyList<PromptImageModel> offered = await prompters.For().ListModels(Setup(service, request.ApiKey), cancellation);
            return new()
            {
                Models = [.. offered.Select(model => new ModelOption { Name = model.Id, IsOpaque = !model.Features.HasFlag(PromptImageFeatures.Transparency) })],
                Problem = offered.Count > 0 ? null : "No image models are offered there.",
            };
        }
        catch (PromptException exception)
        {
            return new() { Problem = exception.Failure.Message };
        }
    }

    /// <inheritdoc />
    public PromptImageSetup Forward(ImageOffer offer, IEngineSink sink)
    {
        // What a service can do follows from its models alone, so neither its address nor its key is needed to describe it.
        IPromptImageGenerator described = generators.Create(Setup(offer.Service with { Server = null }, "none"));
        return new CustomImageSetup { Generator = new ForwardedImages(described, sink, root) };
    }

    private async Task<IReadOnlyList<PromptImageResult>> Generate(GenerateImage request, ImageService service, CancellationToken cancellation)
    {
        ImageRequest image = request.Image;
        IPromptImageGenerator generator = generators.Create(Setup(service, request.ApiKey));
        PromptImageFeatures features = generator.Features;
        List<ReadOnlyMemory<byte>> given = [];
        foreach (string name in image.Files)
        {
            given.Add(await File.ReadAllBytesAsync(Path.Combine(request.Folder, name), cancellation));
        }

        return await generator.Generate(
            new()
            {
                Prompt = image.Prompt,
                Width = image.Width,
                Height = image.Height,
                Count = image.Count,
                Quality = Enum.TryParse(image.Quality, out PromptImageQuality quality) ? quality : PromptImageQuality.Standard,
                Capability = features.HasFlag(PromptImageFeatures.Capability) && Enum.TryParse(image.Capability, out PromptImageCapability capability) ? capability : null,
                Transparent = image.Transparent && features.HasFlag(PromptImageFeatures.Transparency),
                NegativePrompt = image.NegativePrompt,
                Seed = image.Seed,
                Images = image.HasMask ? given[..^1] : given,
                Mask = image.HasMask ? given[^1] : null,
                Strength = image.Strength,
            },
            cancellation);
    }

    private PromptImageSetup Setup(ImageService service, string? key)
    {
        PromptImageModels models = new() { Fast = service.FastModel, Strong = service.StrongModel };
        return service.IsLocal
            ? new LocalImageSetup { Server = new(service.Server ?? "http://localhost:7860"), Models = models }
            : new OpenAiImageSetup { ApiKey = key ?? "", Models = models, BaseUrl = options.OpenAi };
    }

    // A list that cannot be read, or has nothing, says nothing of a model.
    private async Task<IReadOnlyList<string>> Gone(ImageService service, string? key, CancellationToken cancellation)
    {
        string[] named = [.. new[] { service.FastModel, service.StrongModel }.OfType<string>().Distinct()];
        if (named.Length == 0)
        {
            return [];
        }

        try
        {
            IReadOnlyList<PromptImageModel> offered = await prompters.For().ListModels(Setup(service, key), cancellation);
            return offered.Count == 0 ? [] : [.. named.Where(name => offered.All(model => model.Id != name))];
        }
        catch (PromptException)
        {
            return [];
        }
    }

    private string? Kept(string? model, IReadOnlyList<string> gone)
        => model is not null && gone.Contains(model) ? null : model;

    // The AI told may be someone else's, who has no business knowing where a local server is.
    private string Said(PromptException exception, ImageService service)
        => service.IsLocal && exception.Failure.Kind == PromptFailureKind.Connection ? "The local image server does not answer." : exception.Failure.Message;
}
