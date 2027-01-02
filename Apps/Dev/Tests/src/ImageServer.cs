namespace Markwardt.Portal.Dev.Tests;

/// <summary>Stands in for OpenAI's image API and for a local image server, and keeps what it was asked.</summary>
internal sealed class ImageServer : IAsyncDisposable
{
    /// <summary>The start of every PNG.</summary>
    public static byte[] Png { get; } = [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10];

    /// <summary>Starts one.</summary>
    public static async Task<ImageServer> Start()
    {
        ImageServer server = new();
        await server.app.StartAsync();
        return server;
    }

    private readonly WebApplication app;

    private int made;

    private ImageServer()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = null);
        app = builder.Build();
        app.MapGet("/v1/models", () => new { data = Models.Select((id, index) => new { id, created = 1_700_000_000 + index }) });
        app.MapGet("/sdapi/v1/sd-models", () => Models.Select(title => new { title }));
        app.MapPost("/v1/images/{kind}", async (string kind, HttpRequest request) =>
        {
            JsonElement body = await Take(kind, request);
            string model = body.GetProperty("model").GetString()!;
            return !Models.Contains(model)
                ? Results.Json(new { error = new { message = $"The model '{model}' does not exist.", code = "model_not_found" } }, statusCode: 404)
                : Results.Json(new { data = Enumerable.Range(0, body.GetProperty("n").GetInt32()).Select(_ => new { b64_json = Made() }) });
        });
        app.MapPost("/sdapi/v1/{kind}", async (string kind, HttpRequest request) =>
        {
            JsonElement body = await Take(kind, request);
            return Results.Json(new { images = Enumerable.Range(0, body.GetProperty("batch_size").GetInt32()).Select(_ => Made()), info = """{"all_seeds":[7,8,9,10]}""" });
        });
    }

    /// <summary>The address.</summary>
    public Uri Address => new(app.Urls.First());

    /// <summary>The address of what stands in for OpenAI.</summary>
    public Uri OpenAi => new(Address, "v1");

    /// <summary>The models it offers, the newest last.</summary>
    public List<string> Models { get; } = ["gpt-image-2", "gpt-image-2.5-flare", "gpt-image-2.6-sunburst", "gpt-image-2.6-flare"];

    /// <summary>What it was asked, in order: the kind, the body and the key.</summary>
    public List<(string Kind, JsonElement Body, string? Key)> Asked { get; } = [];

    /// <summary>The images it made, in order.</summary>
    public List<byte[]> Images { get; } = [];

    /// <summary>What an image has beyond its start, in bytes.</summary>
    public int Size { get; set; } = 4;

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => app.DisposeAsync();

    private async Task<JsonElement> Take(string kind, HttpRequest request)
    {
        JsonElement body = await request.ReadFromJsonAsync<JsonElement>();
        lock (Asked)
        {
            Asked.Add((kind, body, request.Headers.Authorization.FirstOrDefault()));
        }

        return body;
    }

    private string Made()
    {
        byte[] image = [.. Png, .. Enumerable.Repeat((byte)Interlocked.Increment(ref made), Size)];
        lock (Images)
        {
            Images.Add(image);
        }

        return Convert.ToBase64String(image);
    }
}
