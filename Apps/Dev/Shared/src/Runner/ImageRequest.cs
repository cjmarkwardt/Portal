namespace Markwardt.Portal.Dev.Shared;

/// <summary>Images to make, or to edit others into. Those given go as files of their own, named by <see cref="ImageFiles" />.</summary>
public sealed record ImageRequest
{
    /// <summary>Tells the request of one job apart from another: 32 hexadecimal digits.</summary>
    public required string Id { get; init; }

    /// <summary>What the image shows, or for an edit what the service takes: what to change, or the whole image as it is to be.</summary>
    public required string Prompt { get; init; }

    /// <summary>The width in pixels, or null for the generator's own.</summary>
    public int? Width { get; init; }

    /// <summary>The height in pixels, or null for the generator's own.</summary>
    public int? Height { get; init; }

    /// <summary>How many images to make.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Draft, Standard or High, or null for Standard.</summary>
    public string? Quality { get; init; }

    /// <summary>Fast or Strong, or null for Fast.</summary>
    public string? Capability { get; init; }

    /// <summary>Whether the background is to be transparent.</summary>
    public bool Transparent { get; init; }

    /// <summary>What the image is to leave out.</summary>
    public string? NegativePrompt { get; init; }

    /// <summary>The seed that makes the image repeatable.</summary>
    public long? Seed { get; init; }

    /// <summary>How many images are given to edit, the one edited first.</summary>
    public int Given { get; init; }

    /// <summary>Whether a mask is given that marks what of the first to change.</summary>
    public bool HasMask { get; init; }

    /// <summary>How far an edit may move from the original, from 0 to 1.</summary>
    public double? Strength { get; init; }

    /// <summary>Gets the names of the files given with it.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Files => [.. Enumerable.Range(0, Given).Select(ImageFiles.Given), .. HasMask ? [ImageFiles.Mask] : Array.Empty<string>()];
}
