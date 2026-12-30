namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Gets the models an image service offers.
/// </summary>
public sealed record ListImageServiceModels : IRequest<ModelList>
{
    /// <summary>Whether it is a server of one's own rather than a hosted service.</summary>
    public bool IsLocal { get; init; }

    /// <summary>The address of a server of one's own.</summary>
    public string? Server { get; init; }

    /// <summary>The key of a hosted service.</summary>
    public string? ApiKey { get; init; }
}
