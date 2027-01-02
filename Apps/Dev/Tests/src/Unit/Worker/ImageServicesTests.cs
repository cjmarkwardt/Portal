namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>Images made through Live AI with a service that stands in for the real ones, and what a conversation is told of them.</summary>
public sealed class ImageServicesTests : IAsyncLifetime
{
    private static ImageRequest Asked { get; } = new() { Id = new('a', 32), Prompt = "A cat" };

    private readonly string folder = Directory.CreateTempSubdirectory("devw-").FullName;

    private readonly Mock<IEngineSink> sink = new();

    private Dev.Tests.ImageServer server = null!;

    private Prompters prompters = null!;

    private ImageServices services = null!;

    private string Files => Path.Combine(folder, "files");

    public async Task InitializeAsync()
    {
        server = await Dev.Tests.ImageServer.Start();
        WorkerOptions options = new() { Socket = "s", Data = folder, OpenAi = server.OpenAi };
        Mock<IFileProgram> program = new();
        program.Setup(item => item.Command).Returns("the program");

        // What lists the models is the real Live AI, as its fake asks no service.
        prompters = new(options, new DataFiles(options), program.Object, new Workplaces(program.Object));
        services = new(prompters, options);
        Directory.CreateDirectory(Files);
    }

    public async Task DisposeAsync()
    {
        await prompters.DisposeAsync();
        await server.DisposeAsync();
        Directory.Delete(folder, true);
    }

    [Theory]
    [InlineData(null, null, "Fast", "gpt-image-2.6-flare")]
    [InlineData(null, null, "Strong", "gpt-image-2.6-sunburst")]
    [InlineData("gpt-image-2", null, null, "gpt-image-2")]
    [InlineData("gpt-image-2", null, "Strong", "gpt-image-2.6-sunburst")]
    [InlineData("gpt-image-2", "gpt-image-2", "Strong", "gpt-image-2")]
    public async Task OpenAiUsesThePickedModelOfTheCapabilityOrElseItsNewest(string? fast, string? strong, string? capability, string used)
    {
        GeneratedImages made = await services.Make(new()
        {
            Image = Asked with { Count = 2, Capability = capability, Quality = "High", Width = 2000, Height = 1000 },
            Service = new() { FastModel = fast, StrongModel = strong },
            Folder = Files,
            ApiKey = "key",
        });

        Assert.Equal((null, 2), (made.Problem, made.Images.Count));
        Assert.Empty(made.GoneModels);
        Assert.Equal(server.Images, [.. new[] { 0, 1 }.Select(index => File.ReadAllBytes(Path.Combine(Files, ImageFiles.Made(index))))]);
        (string kind, JsonElement body, string? key) = Assert.Single(server.Asked);
        Assert.Equal(("generations", "Bearer key", used, "high", "1536x1024"), (kind, key, body.GetProperty("model").GetString(), body.GetProperty("quality").GetString(), body.GetProperty("size").GetString()));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("gpt-image-2", false)]
    public async Task ATransparentBackgroundIsOnlyAskedForWhereBothModelsMakeOne(string? strong, bool isTransparent)
    {
        await services.Make(new() { Image = Asked with { Transparent = true }, Service = new() { StrongModel = strong }, Folder = Files, ApiKey = "key" });

        Assert.Equal(isTransparent, Assert.Single(server.Asked).Body.TryGetProperty("background", out _));
    }

    [Fact]
    public async Task OpenAiIsGivenTheImagesAndTheMaskOfAnEdit()
    {
        Give(ImageFiles.Given(0), 1);
        Give(ImageFiles.Given(1), 2);
        Give(ImageFiles.Mask, 3);

        GeneratedImages made = await services.Make(new() { Image = Asked with { Given = 2, HasMask = true }, Service = new(), Folder = Files, ApiKey = "key" });

        Assert.Null(made.Problem);
        (string kind, JsonElement body, _) = Assert.Single(server.Asked);
        Assert.Equal("edits", kind);
        Assert.Equal([1, 2, 3], body.GetProperty("images").EnumerateArray().Append(body.GetProperty("mask")).Select(image => Convert.FromBase64String(image.GetProperty("image_url").GetString()!.Split(',')[1])[^1]));
    }

    [Fact]
    public async Task ALocalServerRepaintsOneImage()
    {
        Give(ImageFiles.Given(0), 1);

        GeneratedImages made = await services.Make(new()
        {
            Image = Asked with { Given = 1, Strength = 0.4, NegativePrompt = "Dogs", Seed = 5, Capability = "Strong", Quality = "Draft" },
            Service = new() { IsLocal = true, Server = server.Address.ToString(), FastModel = "quick", StrongModel = "fine" },
            Folder = Files,
        });

        Assert.Equal((null, 7), (made.Problem, Assert.Single(made.Images).Seed));
        (string kind, JsonElement body, string? key) = Assert.Single(server.Asked);
        Assert.Equal(("img2img", (string?)null, 0.4, "Dogs", 5), (kind, key, body.GetProperty("denoising_strength").GetDouble(), body.GetProperty("negative_prompt").GetString(), body.GetProperty("seed").GetInt32()));
        Assert.Equal("fine", body.GetProperty("override_settings").GetProperty("sd_model_checkpoint").GetString());
        Assert.Equal(1, Convert.FromBase64String(body.GetProperty("init_images")[0].GetString()!)[^1]);
    }

    [Fact]
    public async Task AModelThatIsGoneGivesWayToTheNewest()
    {
        GeneratedImages made = await services.Make(new() { Image = Asked, Service = new() { FastModel = "gpt-image-1", StrongModel = "gpt-image-2" }, Folder = Files, ApiKey = "key" });

        Assert.Equal((null, 1), (made.Problem, made.Images.Count));
        Assert.Equal(["gpt-image-1"], made.GoneModels);
        Assert.Equal(["gpt-image-1", "gpt-image-2.6-flare"], server.Asked.Select(asked => asked.Body.GetProperty("model").GetString()));
    }

    [Fact]
    public async Task ARefusalOrAServerThatIsAwayIsSaid()
    {
        GeneratedImages keyless = await services.Make(new() { Image = Asked, Service = new(), Folder = Files });
        GeneratedImages away = await services.Make(new() { Image = Asked, Service = new() { IsLocal = true, Server = "http://127.0.0.1:1", FastModel = "m", StrongModel = "m" }, Folder = Files });

        Assert.Equal("The image service needs an API key.", keyless.Problem);
        Assert.Equal("The local image server does not answer.", away.Problem);
        Assert.Empty(server.Asked);
    }

    [Theory]
    [InlineData(false, new[] { "gpt-image-2" })]
    [InlineData(true, new[] { "gpt-image-2", "gpt-image-2.5-flare", "gpt-image-2.6-flare", "gpt-image-2.6-sunburst" })]
    public async Task ModelsAreListedWithWhetherTheyMakeTransparentBackgrounds(bool isLocal, string[] opaque)
    {
        ModelList list = await services.Models(new() { Service = new() { IsLocal = isLocal, Server = server.Address.ToString() }, ApiKey = "key" });

        Assert.Null(list.Problem);
        Assert.Equal(4, list.Models.Count);
        Assert.Equal(opaque, list.Models.Where(model => model.IsOpaque).Select(model => model.Name));
    }

    [Theory]
    [InlineData(false, null, null, PromptImageFeatures.Capability | PromptImageFeatures.Transparency | PromptImageFeatures.References, PromptImageFeatures.Strength)]
    [InlineData(false, "gpt-image-2", "gpt-image-2", PromptImageFeatures.References, PromptImageFeatures.Capability | PromptImageFeatures.Transparency)]
    [InlineData(true, "a", "b", PromptImageFeatures.Capability | PromptImageFeatures.Strength, PromptImageFeatures.References | PromptImageFeatures.Transparency)]
    [InlineData(true, "a", "a", PromptImageFeatures.Strength, PromptImageFeatures.Capability | PromptImageFeatures.Transparency)]
    public void AConversationIsToldWhatItsImageEngineCanDo(bool isLocal, string? fast, string? strong, PromptImageFeatures has, PromptImageFeatures lacks)
    {
        IPromptImageGenerator generator = Forwarded(new() { IsLocal = isLocal, FastModel = fast, StrongModel = strong });

        Assert.Equal((has, PromptImageFeatures.None), (generator.Features & has, generator.Features & lacks));
        Assert.Contains(isLocal ? "the description is not an instruction" : "the description says what to change", generator.PromptGuide, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatTheAiAsksForIsPassedOnWithItsFilesAndNothingStaysBehind()
    {
        (ImageRequest Request, string Folder, byte[][] Given) passed = (Asked, "", []);
        sink.Setup(item => item.Image(It.IsAny<ImageRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((ImageRequest request, string at, CancellationToken _) =>
        {
            passed = (request, at, [.. request.Files.Select(name => File.ReadAllBytes(Path.Combine(at, name)))]);
            File.WriteAllBytes(Path.Combine(at, ImageFiles.Made(0)), [9]);
            return new() { IsDone = true, Images = [new() { Seed = 4 }] };
        });

        IReadOnlyList<PromptImageResult> made = await Forwarded(new()).Generate(new()
        {
            Prompt = "A hat",
            Width = 640,
            Height = 480,
            Count = 3,
            Quality = PromptImageQuality.High,
            Capability = PromptImageCapability.Strong,
            Transparent = true,
            NegativePrompt = "Dogs",
            Seed = 5,
            Strength = 0.5,
            Images = [new byte[] { 1 }, new byte[] { 2 }],
            Mask = new byte[] { 3 },
        });

        Assert.Equal(
            new ImageRequest { Id = passed.Request.Id, Prompt = "A hat", Width = 640, Height = 480, Count = 3, Quality = "High", Capability = "Strong", Transparent = true, NegativePrompt = "Dogs", Seed = 5, Strength = 0.5, Given = 2, HasMask = true },
            passed.Request);
        Assert.Equal([[1], [2], [3]], passed.Given);
        PromptImageResult image = Assert.Single(made);
        Assert.Equal([9], image.Content.ToArray());
        Assert.Equal(4, image.Seed);
        Assert.False(Directory.Exists(passed.Folder));
    }

    [Fact]
    public async Task WhyThereIsNoImageIsWhatTheAiReads()
    {
        sink.Setup(item => item.Image(It.IsAny<ImageRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ImageAnswer { IsDone = true, Problem = "At its limit." });

        Assert.Equal("At its limit.", (await Assert.ThrowsAsync<InvalidOperationException>(() => Forwarded(new()).Generate(new() { Prompt = "A cat" }))).Message);
        Assert.Empty(Directory.GetDirectories(Path.Combine(folder, "images")));
    }

    private IPromptImageGenerator Forwarded(ImageService service)
        => Assert.IsType<CustomImageSetup>(services.Forward(new() { Service = service }, sink.Object)).Generator;

    private void Give(string name, byte mark)
        => File.WriteAllBytes(Path.Combine(Files, name), [.. Dev.Tests.ImageServer.Png, mark]);
}
