namespace Markwardt.Portal.Dev.Shared;

/// <summary>An image to make.</summary>
public sealed record ImageRequest
{
    /// <summary>Tells the request of one job apart from another.</summary>
    public required string Id { get; init; }

    /// <summary>What the image shows.</summary>
    public required string Prompt { get; init; }

    /// <summary>The width in pixels, or null for the generator's own.</summary>
    public int? Width { get; init; }

    /// <summary>The height in pixels, or null for the generator's own.</summary>
    public int? Height { get; init; }

    /// <summary>How many images to make.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Draft, Standard or High.</summary>
    public string? Quality { get; init; }

    /// <summary>Whether the background is to be transparent.</summary>
    public bool Transparent { get; init; }

    /// <summary>Whether the image engine is a local server.</summary>
    public bool IsLocal { get; init; }

    /// <summary>The address of the local server.</summary>
    public string? Server { get; init; }

    /// <summary>The model to use, or null for the service's usual one.</summary>
    public string? Model { get; init; }
}
