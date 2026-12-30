namespace Markwardt.Portal.Dev;

/// <summary>The image engine and settings a piece of work makes images with.</summary>
internal sealed record ImageUse
{
    /// <summary>Gets or sets the image engine.</summary>
    public required string ImageEngineId { get; set; }

    /// <summary>Gets or sets the model, or null for the service's own choice.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets the quality, or null for the AI to choose.</summary>
    public string? Quality { get; set; }
}
