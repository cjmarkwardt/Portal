namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Gets the models an image service offers.
/// </summary>
public sealed record ListImageServiceModels : IRequest<ModelList>
{
    /// <summary>The service.</summary>
    public required ImageService Service { get; init; }

    /// <summary>The key of a hosted service.</summary>
    public string? ApiKey { get; init; }
}
