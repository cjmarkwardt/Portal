namespace Markwardt.Portal.Dev.Worker;

/// <summary>Makes images: with OpenAI, or with a Stable Diffusion server that has the AUTOMATIC1111 API.</summary>
internal interface IImageMaker
{
    /// <summary>Makes images.</summary>
    /// <param name="request">What to make.</param>
    /// <param name="cancellation">Gives it up.</param>
    /// <returns>The images, or why there are none.</returns>
    Task<ImageAnswer> Make(GenerateImage request, CancellationToken cancellation = default);

    /// <summary>Gets the models a service offers.</summary>
    /// <param name="request">The service.</param>
    /// <param name="cancellation">Gives it up.</param>
    /// <returns>The models, or why there are none.</returns>
    Task<ModelList> Models(ListImageServiceModels request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="http">Sends the requests.</param>
internal sealed class ImageMaker(HttpClient http) : IImageMaker
{
    private readonly string hosted = "https://api.openai.com/v1";

    private readonly string localDefault = "http://localhost:7860";

    private readonly string family = "gpt-image-";

    /// <inheritdoc />
    public async Task<ImageAnswer> Make(GenerateImage request, CancellationToken cancellation = default)
    {
        ImageRequest image = request.Image;
        try
        {
            IReadOnlyList<string> made = image.IsLocal ? await Local(image, cancellation) : await Hosted(image, request.ApiKey, cancellation);
            return new() { IsDone = true, Images = made, Problem = made.Count > 0 ? null : "No image was made." };
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or UriFormatException
            || (exception is OperationCanceledException && !cancellation.IsCancellationRequested))
        {
            return new() { IsDone = true, Problem = exception.Message };
        }
    }

    /// <inheritdoc />
    public async Task<ModelList> Models(ListImageServiceModels request, CancellationToken cancellation = default)
    {
        try
        {
            string[] names;
            if (request.IsLocal)
            {
                JsonElement models = await Send(HttpMethod.Get, $"{Server(request.Server)}/sdapi/v1/sd-models", null, null, cancellation);
                names = [.. models.EnumerateArray().Select(model => model.GetProperty("title").GetString()!)];
            }
            else
            {
                if (string.IsNullOrEmpty(request.ApiKey))
                {
                    return new() { Problem = "It has no API key." };
                }

                names = await HostedModels(request.ApiKey, cancellation);
            }

            return new() { Models = [.. names.Select(name => new ModelOption { Name = name })], Problem = names.Length > 0 ? null : "No image models are offered there." };
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or UriFormatException
            || (exception is OperationCanceledException && !cancellation.IsCancellationRequested))
        {
            return new() { Problem = exception.Message };
        }
    }

    private string Server(string? server)
        => (server ?? localDefault).TrimEnd('/');

    private async Task<string[]> HostedModels(string key, CancellationToken cancellation)
    {
        JsonElement list = await Send(HttpMethod.Get, $"{hosted}/models", key, null, cancellation);
        return [.. list.GetProperty("data").EnumerateArray()
            .Select(model => model.GetProperty("id").GetString()!)
            .Where(id => id.StartsWith(family, StringComparison.Ordinal))
            .OrderByDescending(Generation)
            .ThenByDescending(id => id.EndsWith("-flare", StringComparison.Ordinal))
            .ThenBy(id => id.Length)
            .ThenByDescending(id => id, StringComparer.Ordinal)];
    }

    private Version Generation(string id)
    {
        string number = id[family.Length..].Split('-')[0];
        return Version.TryParse(number.Contains('.') ? number : $"{number}.0", out Version? version) ? version : new(0, 0);
    }

    private async Task<IReadOnlyList<string>> Hosted(ImageRequest image, string? key, CancellationToken cancellation)
    {
        if (string.IsNullOrEmpty(key))
        {
            throw new InvalidOperationException("The image engine has no API key.");
        }

        // The service makes three shapes; the one nearest to what was asked is taken.
        double shape = image is { Width: > 0 and { } width, Height: > 0 and { } height } ? (double)width / height : 1;
        Dictionary<string, object> body = new()
        {
            // OpenAI retires image models, so none is named here: one left to the default takes the newest offered.
            ["model"] = image.Model ?? (await HostedModels(key, cancellation)).FirstOrDefault() ?? throw new InvalidOperationException("No image models are offered there."),
            ["prompt"] = image.Prompt,
            ["n"] = image.Count,
            ["size"] = shape > 1.2 ? "1536x1024" : shape < 0.83 ? "1024x1536" : "1024x1024",
            ["quality"] = image.Quality switch { "Draft" => "low", "High" => "high", _ => "medium" },
        };
        if (image.Transparent)
        {
            body["background"] = "transparent";
        }

        JsonElement made = await Send(HttpMethod.Post, $"{hosted}/images/generations", key, body, cancellation);
        return [.. made.GetProperty("data").EnumerateArray().Select(item => item.GetProperty("b64_json").GetString()!)];
    }

    private async Task<IReadOnlyList<string>> Local(ImageRequest image, CancellationToken cancellation)
    {
        Dictionary<string, object> body = new()
        {
            ["prompt"] = image.Prompt,
            ["width"] = image.Width is > 0 and { } width ? Math.Min(width, 2048) : 1024,
            ["height"] = image.Height is > 0 and { } height ? Math.Min(height, 2048) : 1024,
            ["n_iter"] = image.Count,
            ["steps"] = image.Quality switch { "Draft" => 12, "High" => 45, _ => 28 },
        };
        if (image.Model is { Length: > 0 } model)
        {
            body["override_settings"] = new Dictionary<string, object> { ["sd_model_checkpoint"] = model };
        }

        JsonElement made = await Send(HttpMethod.Post, $"{Server(image.Server)}/sdapi/v1/txt2img", null, body, cancellation);
        return [.. made.GetProperty("images").EnumerateArray().Take(image.Count).Select(item => item.GetString()!)];
    }

    private async Task<JsonElement> Send(HttpMethod method, string url, string? key, object? body, CancellationToken cancellation)
    {
        using HttpRequestMessage request = new(method, url);
        if (key is not null)
        {
            request.Headers.Authorization = new("Bearer", key);
        }

        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        using HttpResponseMessage response = await http.SendAsync(request, cancellation);
        string text = await response.Content.ReadAsStringAsync(cancellation);
        if (!response.IsSuccessStatusCode)
        {
            // The service's own words say what is wrong, such as a refused prompt; they never hold the key.
            string said = text.Length > 500 ? text[..500] : text;
            throw new HttpRequestException($"The image service answered {(int)response.StatusCode}. {said}");
        }

        using JsonDocument document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
