namespace Markwardt.Portal.Dev.Shared;

/// <summary>Reads the models an image engine's service or server lists, for one that is saved or one being added.</summary>
public sealed record ListImageModels : IRequest<ModelList>
{
    /// <summary>The image engine, or null for one being added.</summary>
    public string? ImageEngineId { get; init; }

    /// <summary>The runner one being added is on.</summary>
    public string? RunnerId { get; init; }

    /// <summary>Whether one being added is a local image server.</summary>
    public bool IsLocal { get; init; } = false;

    /// <summary>The address to ask, or null for the one kept.</summary>
    public string? Server { get; init; }

    /// <summary>The key to ask with, or null for the one kept.</summary>
    public string? ApiKey { get; init; }
}
