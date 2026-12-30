namespace Markwardt.Portal.Dev.Shared;

/// <summary>Reads the models an image engine's service or server lists.</summary>
public sealed record ListImageModels : IRequest<ModelList>
{
    /// <summary>The image engine.</summary>
    public required string ImageEngineId { get; init; }
}
