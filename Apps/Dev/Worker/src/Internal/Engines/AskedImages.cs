namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The tool an AI makes images with: whoever runs the worker makes them, as the service and its key are not the
/// worker's.
/// </summary>
/// <param name="sink">Is asked for them.</param>
/// <param name="files">The files of the AI's workspace, where they are saved.</param>
internal sealed class AskedImages(IEngineSink sink, IStore files)
{
    /// <summary>Gets the tool.</summary>
    public PromptTool Tool
        => PromptTool.Create<Request, string>(
            "generate_image",
            "Makes images from a description and saves them as files in the workspace. Give the path to save to, within the product, such as Product/art/hero.png; more than one image gets numbers added. Width and height are in pixels, quality is Draft, Standard or High.",
            Make);

    private async Task<string> Make(Request request, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(request.Prompt) || string.IsNullOrWhiteSpace(request.Path))
        {
            throw new ArgumentException("Give a description and a path.");
        }

        ImageAnswer answer = await sink.Image(
            new ImageRequest
            {
                Id = Guid.NewGuid().ToString("n"),
                Prompt = request.Prompt,
                Width = request.Width,
                Height = request.Height,
                Count = Math.Clamp(request.Count ?? 1, 1, 4),
                Quality = request.Quality,
                Transparent = request.Transparent ?? false,
            },
            cancellation);
        if (answer.Images.Count == 0)
        {
            throw new InvalidOperationException(answer.Problem ?? "No image was made.");
        }

        List<string> saved = [];
        foreach (string image in answer.Images)
        {
            byte[] content = Convert.FromBase64String(image);
            string stem = System.IO.Path.ChangeExtension(request.Path, null);
            string number = answer.Images.Count > 1 ? $"-{saved.Count + 1}" : "";
            string path = $"{stem}{number}{Extension(content)}";
            await using Stream stream = await files.Open(path, StoreOpenMode.Replace, cancellation);
            await stream.WriteAsync(content, cancellation);
            saved.Add(path);
        }

        return $"Saved: {string.Join(", ", saved)}";
    }

    private string Extension(ReadOnlySpan<byte> content)
        => content switch
        {
            [0xFF, 0xD8, ..] => ".jpg",
            [(byte)'R', (byte)'I', (byte)'F', (byte)'F', ..] => ".webp",
            [(byte)'G', (byte)'I', (byte)'F', ..] => ".gif",
            _ => ".png",
        };

    private sealed record Request
    {
        /// <summary>Gets what the image shows.</summary>
        public required string Prompt { get; init; }

        /// <summary>Gets where to save it.</summary>
        public required string Path { get; init; }

        /// <summary>Gets the width in pixels.</summary>
        public int? Width { get; init; }

        /// <summary>Gets the height in pixels.</summary>
        public int? Height { get; init; }

        /// <summary>Gets how many to make, up to four.</summary>
        public int? Count { get; init; }

        /// <summary>Gets the quality.</summary>
        public string? Quality { get; init; }

        /// <summary>Gets whether the background is to be transparent.</summary>
        public bool? Transparent { get; init; }
    }
}
