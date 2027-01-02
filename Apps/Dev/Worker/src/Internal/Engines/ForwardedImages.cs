namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Makes the images an AI asks for by having whoever runs the worker make them, as the service and its key are not the
/// worker's. What is given and what is made are files in a folder of the request.
/// </summary>
/// <param name="described">A generator for the same service, which only says what can be asked of it and how.</param>
/// <param name="sink">Is asked for the images.</param>
/// <param name="root">The folder for those of the requests.</param>
internal sealed class ForwardedImages(IPromptImageGenerator described, IEngineSink sink, string root) : IPromptImageGenerator
{
    /// <inheritdoc />
    public PromptImageFeatures Features => described.Features;

    /// <inheritdoc />
    public string? PromptGuide => described.PromptGuide;

    /// <inheritdoc />
    public async Task<IReadOnlyList<PromptImageResult>> Generate(PromptImageRequest request, CancellationToken cancellation = default)
    {
        ImageRequest asked = new()
        {
            Id = Guid.NewGuid().ToString("n"),
            Prompt = request.Prompt,
            Width = request.Width,
            Height = request.Height,
            Count = request.Count,
            Quality = request.Quality.ToString(),
            Capability = request.Capability?.ToString(),
            Transparent = request.Transparent,
            NegativePrompt = request.NegativePrompt,
            Seed = request.Seed,
            Given = request.Images.Count,
            HasMask = request.Mask is not null,
            Strength = request.Strength,
        };
        string folder = Path.Combine(root, asked.Id);
        Directory.CreateDirectory(folder);
        try
        {
            foreach ((string name, ReadOnlyMemory<byte> content) in asked.Files.Zip(request.Mask is { } mask ? request.Images.Append(mask) : request.Images))
            {
                await File.WriteAllBytesAsync(Path.Combine(folder, name), content, cancellation);
            }

            ImageAnswer answer = await sink.Image(asked, folder, cancellation);
            if (answer.Problem is not null || answer.Images.Count == 0)
            {
                throw new InvalidOperationException(answer.Problem ?? "No image was made.");
            }

            List<PromptImageResult> made = [];
            foreach ((int index, MadeImage image) in answer.Images.Index())
            {
                made.Add(new() { Content = await File.ReadAllBytesAsync(Path.Combine(folder, ImageFiles.Made(index)), cancellation), Seed = image.Seed });
            }

            return made;
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
