namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Deletes a file that was taken off before it was sent. A file something uses is left alone.
/// </summary>
public sealed record DiscardAttachment : IRequest<Done>
{
    /// <summary>The file.</summary>
    public required string AttachmentId { get; init; }
}
