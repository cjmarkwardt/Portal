namespace Markwardt.Portal.Dev.Shared;

/// <summary>Removes an image engine, which takes it out of every agent.</summary>
public sealed record RemoveImageEngine : IRequest<Done>
{
    /// <summary>The image engine.</summary>
    public required string ImageEngineId { get; init; }
}
