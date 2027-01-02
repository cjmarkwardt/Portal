namespace Markwardt.Portal.Dev.Shared;

/// <summary>What an image engine makes images with.</summary>
public sealed record ImageService
{
    /// <summary>Gets a value indicating whether it is a local image server rather than OpenAI.</summary>
    public bool IsLocal { get; init; }

    /// <summary>Gets the address of the local server, which is only told to the runner it is for.</summary>
    public string? Server { get; init; }

    /// <summary>Gets the model for most images, or null for OpenAI's newest Flare model.</summary>
    public string? FastModel { get; init; }

    /// <summary>Gets the model for images with fine detail, or null for OpenAI's newest Sunburst model.</summary>
    public string? StrongModel { get; init; }
}
