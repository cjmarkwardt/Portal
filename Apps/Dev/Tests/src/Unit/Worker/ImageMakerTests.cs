namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ImageMakerTests : IDisposable
{
    private readonly Mock<HttpMessageHandler> handler = new();

    private readonly List<(string Url, string? Authorization, string Body)> sent = [];

    private readonly HttpClient http;

    public ImageMakerTests()
        => http = new(handler.Object);

    public void Dispose()
        => http.Dispose();

    private ImageMaker Answering(string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken cancellation) =>
            {
                string content = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellation);
                sent.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), content));
                return new HttpResponseMessage(status) { Content = new StringContent(body) };
            });
        return new(http);
    }

    private JsonElement Body()
    {
        using JsonDocument document = JsonDocument.Parse(sent[^1].Body);
        return document.RootElement.Clone();
    }

    [Theory]
    [InlineData(1920, 1080, "1536x1024", "Draft", "low")]
    [InlineData(600, 900, "1024x1536", "High", "high")]
    [InlineData(null, null, "1024x1024", "Standard", "medium")]
    public async Task OpenAiIsAskedForTheNearestShapeAndTheQualityWithTheKey(int? width, int? height, string size, string quality, string asked)
    {
        ImageMaker maker = Answering("""{"data":[{"b64_json":"aGk="}]}""");

        ImageAnswer answer = await maker.Make(new() { Image = new() { Id = "1", Prompt = "A cat", Width = width, Height = height, Quality = quality, Transparent = true, Model = "gpt-image-2.5-flare" }, ApiKey = "key" });

        Assert.Equal(("aGk=", (string?)null), (Assert.Single(answer.Images), answer.Problem));
        Assert.Equal(("https://api.openai.com/v1/images/generations", "Bearer key"), (sent[^1].Url, sent[^1].Authorization));
        Assert.Equal((size, asked, "transparent"), (Body().GetProperty("size").GetString(), Body().GetProperty("quality").GetString(), Body().GetProperty("background").GetString()));
    }

    [Fact]
    public async Task ALocalServerIsAskedWithoutAKeyAndGivesNoMoreThanAsked()
    {
        ImageMaker maker = Answering("""{"images":["one","grid"]}""");

        ImageAnswer answer = await maker.Make(new() { Image = new() { Id = "1", Prompt = "A cat", Width = 4000, Count = 1, Quality = "Draft", IsLocal = true, Server = "http://painter:7860/", Model = "sd" }, ApiKey = "key" });

        Assert.Equal("one", Assert.Single(answer.Images));
        Assert.Equal(("http://painter:7860/sdapi/v1/txt2img", (string?)null), (sent[^1].Url, sent[^1].Authorization));
        Assert.Equal((2048, 12, "sd"), (Body().GetProperty("width").GetInt32(), Body().GetProperty("steps").GetInt32(), Body().GetProperty("override_settings").GetProperty("sd_model_checkpoint").GetString()));
    }

    [Fact]
    public async Task ARefusalIsSaidInTheServicesWordsAndOpenAiNeedsAKey()
    {
        ImageMaker maker = Answering("Your prompt was refused.", HttpStatusCode.BadRequest);
        ImageRequest image = new() { Id = "1", Prompt = "A cat" };

        ImageAnswer refused = await maker.Make(new() { Image = image, ApiKey = "key" });
        ImageAnswer keyless = await maker.Make(new() { Image = image });

        Assert.Equal("The image service answered 400. Your prompt was refused.", refused.Problem);
        Assert.Equal("The image engine has no API key.", keyless.Problem);
        Assert.Empty(refused.Images);
        Assert.Single(sent);
    }

    [Fact]
    public async Task AModelLeftToTheDefaultIsTheNewestOfferedAndItsQuickOne()
    {
        ImageMaker maker = Answering("""{"data":[{"id":"gpt-image-2"},{"id":"gpt-image-2.6-sunburst","b64_json":"aGk="},{"id":"gpt-4"},{"id":"gpt-image-2.5-flare"},{"id":"gpt-image-2.6-flare"},{"id":"gpt-image-2.6-flare-2026-09-01"}]}""");
        string listing = """{"data":[{"id":"gpt-image-2"},{"id":"gpt-image-2.6-sunburst"},{"id":"gpt-4"},{"id":"gpt-image-2.5-flare"},{"id":"gpt-image-2.6-flare"},{"id":"gpt-image-2.6-flare-2026-09-01"}]}""";
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken cancellation) =>
            {
                string content = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellation);
                sent.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), content));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.Method == HttpMethod.Get ? listing : """{"data":[{"b64_json":"aGk="}]}""") };
            });

        ModelList models = await maker.Models(new() { ApiKey = "key" });
        ImageAnswer answer = await maker.Make(new() { Image = new() { Id = "1", Prompt = "A cat" }, ApiKey = "key" });

        Assert.Equal(["gpt-image-2.6-flare", "gpt-image-2.6-sunburst", "gpt-image-2.6-flare-2026-09-01", "gpt-image-2.5-flare", "gpt-image-2"], models.Models.Select(model => model.Name));
        Assert.Equal("aGk=", Assert.Single(answer.Images));
        Assert.Equal("gpt-image-2.6-flare", Body().GetProperty("model").GetString());
    }

    [Theory]
    [InlineData(true, """[{"title":"sd-xl"}]""", "sd-xl")]
    [InlineData(false, """{"data":[{"id":"gpt-4"},{"id":"gpt-image-1"}]}""", "gpt-image-1")]
    public async Task TheModelsOfAServiceAreThoseThatMakeImages(bool isLocal, string body, string model)
    {
        ImageMaker maker = Answering(body);

        ModelList models = await maker.Models(new() { IsLocal = isLocal, ApiKey = "key" });

        Assert.Equal(model, Assert.Single(models.Models).Name);
        Assert.Equal(isLocal ? "http://localhost:7860/sdapi/v1/sd-models" : "https://api.openai.com/v1/models", sent[^1].Url);
    }
}
