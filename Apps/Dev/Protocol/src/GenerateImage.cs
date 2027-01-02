namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Makes images with an image service.
/// </summary>
public sealed record GenerateImage : IRequest<GeneratedImages>
{
    /// <summary>What to make.</summary>
    public required ImageRequest Image { get; init; }

    /// <summary>What to make it with.</summary>
    public required ImageService Service { get; init; }

    /// <summary>The folder with the files given for it, where those made are put too; each is named by <see cref="ImageFiles" />.</summary>
    public required string Folder { get; init; }

    /// <summary>The key of a hosted service.</summary>
    public string? ApiKey { get; init; }
}

/// <summary>
/// The images made, or why there are none.
/// </summary>
public sealed record GeneratedImages
{
    /// <summary>The images, in the order of their files.</summary>
    public IReadOnlyList<MadeImage> Images { get; init; } = [];

    /// <summary>The models named that the service no longer offers, in whose place its newest are used.</summary>
    public IReadOnlyList<string> GoneModels { get; init; } = [];

    /// <summary>Why there are none.</summary>
    public string? Problem { get; init; }
}
