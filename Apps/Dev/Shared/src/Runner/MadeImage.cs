namespace Markwardt.Portal.Dev.Shared;

/// <summary>One image made, whose content goes as a file of its own.</summary>
public sealed record MadeImage
{
    /// <summary>Gets the seed it was made with, or null when the service does not say.</summary>
    public long? Seed { get; init; }
}
