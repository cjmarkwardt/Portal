namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Makes images with an image service.
/// </summary>
public sealed record GenerateImage : IRequest<ImageAnswer>
{
    /// <summary>What to make, and with what.</summary>
    public required ImageRequest Image { get; init; }

    /// <summary>The key of a hosted service.</summary>
    public string? ApiKey { get; init; }
}
