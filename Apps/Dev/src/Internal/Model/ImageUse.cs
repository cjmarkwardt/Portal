namespace Markwardt.Portal.Dev;

/// <summary>The image engine and settings a piece of work makes images with.</summary>
internal sealed record ImageUse
{
    /// <summary>Gets or sets the image engine.</summary>
    public required string ImageEngineId { get; set; }

    /// <summary>Gets or sets the quality, or null for the AI to choose.</summary>
    public string? Quality { get; set; }

    /// <summary>Gets or sets a value indicating whether it may also change images there are.</summary>
    public bool Edits { get; set; }
}
