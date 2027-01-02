namespace Markwardt.Portal.Dev.Shared;

/// <summary>What the AI of a job may do with images, from which follows what it is told of them.</summary>
public sealed record ImageOffer
{
    /// <summary>Gets what its images are made with, without the address.</summary>
    public required ImageService Service { get; init; }

    /// <summary>Gets a value indicating whether it may also change images there are.</summary>
    public bool MayEdit { get; init; }
}
