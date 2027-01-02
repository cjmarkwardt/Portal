namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner taking images between its worker and Dev.</summary>
public sealed class ImageRelayTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("devr-").FullName;

    private readonly Mock<ILocalWorker> worker = new();

    private readonly Mock<IDevClient> client = new();

    private readonly List<string> steps = [];

    private readonly ImageRequest image = new() { Id = "request", Prompt = "A cat", Given = 1, HasMask = true };

    public ImageRelayTests()
    {
        client.Setup(item => item.UploadImage("job", "request", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, string, CancellationToken>((_, _, name, _, _) => steps.Add($"sent {name}")).Returns(Task.CompletedTask);
        client.Setup(item => item.DownloadImage("job", "request", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, string, CancellationToken>((_, _, name, _, _) => steps.Add($"fetched {name}")).Returns(Task.CompletedTask);
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>())).Callback(() => steps.Add("dropped")).ReturnsAsync(new Done());
        worker.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>())).Callback(() => steps.Add("answered")).ReturnsAsync(new Done());
    }

    private ImageRelay Relay => new(new(folder), worker.Object);

    public void Dispose()
        => Directory.Delete(folder, true);

    [Fact]
    public async Task ARequestIsSentWithItsFilesAndAskedForUntilItIsDone()
    {
        Queue<ImageAnswer> answers = new([new(), new(), new() { IsDone = true, Images = [new() { Seed = 1 }, new()] }]);
        client.Setup(item => item.Send(It.IsAny<IRequest<ImageAnswer>>(), It.IsAny<CancellationToken>())).Callback(() => steps.Add("asked")).ReturnsAsync(answers.Dequeue);

        await Relay.Pass(client.Object, "job", image, folder);

        Assert.Equal(["sent given-0", "sent mask", "asked", "asked", "asked", "fetched made-0", "fetched made-1", "answered", "dropped"], steps);
        worker.Verify(item => item.Send(It.Is<AnswerImage>(answer => answer.RequestId == "request" && answer.Problem == null && answer.Images.Count == 2), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ARefusalIsToldToTheAi()
    {
        client.Setup(item => item.UploadImage("job", "request", "mask", It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("Too large."));

        await Relay.Pass(client.Object, "job", image, folder);

        worker.Verify(item => item.Send(It.Is<AnswerImage>(answer => answer.Problem == "Too large." && answer.Images.Count == 0), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnImageEngineHereMakesThemWithItsKeyAndSaysSoEvenWhenTheyCannotBeSent(bool isRefused)
    {
        GenerateImage? asked = null;
        worker.Setup(item => item.Send(It.IsAny<IRequest<GeneratedImages>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<GeneratedImages>, CancellationToken>((request, _) => asked = (GenerateImage)request)
            .ReturnsAsync(new GeneratedImages { Images = [new()], GoneModels = ["old"] });
        if (isRefused)
        {
            client.Setup(item => item.UploadImage("job", "request", "made-0", It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("Too large."));
        }

        ReportAnswer answer = await Relay.Make(client.Object, new() { Id = "query", Kind = RunnerQueryKind.Image, Place = "Desk", Provider = ProviderKind.Claude, Image = image, ImageJobId = "job", ImageService = new() { FastModel = "old" } }, "key");

        Assert.Equal(("key", "old", image), (asked!.ApiKey, asked.Service.FastModel, asked.Image));
        Assert.Equal(["fetched given-0", "fetched mask", .. isRefused ? Array.Empty<string>() : ["sent made-0"]], steps);
        Assert.Single(answer.Images);
        Assert.Equal(["old"], answer.GoneModels);
        Assert.Equal(isRefused, answer.Problem?.Contains("Too large.", StringComparison.Ordinal) == true);
        Assert.False(Directory.Exists(asked.Folder));
    }
}
